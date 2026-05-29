using System.Net;
using System.Threading.RateLimiting;
using Asp.Versioning;
using CleanArcStack.API.Middleware;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi.Models;

namespace CleanArcStack.API;

public static class DependencyInjection
{
    public const string CorsPolicyName = "ReactApp";

    public static IServiceCollection AddApi(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();
        
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });
        
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: $"api:{httpContext.Connection.RemoteIpAddress ?? IPAddress.None}",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 100,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddFixedWindowLimiter("auth", rateLimiterOptions =>
            {
                rateLimiterOptions.PermitLimit = 10;
                rateLimiterOptions.Window = TimeSpan.FromMinutes(1);
                rateLimiterOptions.QueueLimit = 0;
                rateLimiterOptions.AutoReplenishment = true;
            });
        });
        
        services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
        
        var allowedOrigins = configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(options =>
            options.AddPolicy(CorsPolicyName, policy => policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials()));

        services.AddControllers();
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true;
        });
        
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();

                document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Paste the JWT access token returned by /auth/login."
                };

                document.Components.SecuritySchemes["ApiKey"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = "X-Api-Key",
                    Description = "Application API key — required on every request."
                };

                document.SecurityRequirements.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                    }] = [],
                    [new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "ApiKey" }
                    }] = []
                });

                return Task.CompletedTask;
            });
        });
        
        // AddHealthChecks burada kayıt edilir (Infrastructure'daki AddHealthMonitoring da çağırır —
        // idempotent, iki kez çağrılması sorun değil). API katmanında kayıt etmek, Infrastructure
        // kayıt sırasında bir hata oluşsa bile MapHealthChecks'in patlamamasını garantiler.
        services.AddHealthChecks();

        var healthCheckEndpoints = ResolveHealthCheckUiEndpoints(configuration);

        services
            .AddHealthChecksUI(setup =>
            {
                setup.SetEvaluationTimeInSeconds(
                    configuration.GetValue<int?>("HealthChecksUI:EvaluationTimeInSeconds") ?? 15);
                setup.MaximumHistoryEntriesPerEndpoint(
                    configuration.GetValue<int?>("HealthChecksUI:MaximumHistoryEntriesPerEndpoint") ?? 50);
                setup.SetApiMaxActiveRequests(
                    configuration.GetValue<int?>("HealthChecksUI:ApiMaxActiveRequests") ?? 3);

                foreach (var endpoint in healthCheckEndpoints)
                    setup.AddHealthCheckEndpoint(endpoint.Name, endpoint.Uri);
            })
            .AddInMemoryStorage();

        return services;
    }
    
    private sealed record HealthCheckUiEndpoint(string Name, string Uri);
    private static bool TryGetApplicationBaseUri(IConfiguration configuration, out Uri? baseUri)
    {
        var urls = configuration["ASPNETCORE_URLS"];
        if (!string.IsNullOrWhiteSpace(urls))
        {
            var firstUrl = urls
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(firstUrl)
                && Uri.TryCreate(firstUrl, UriKind.Absolute, out var resolvedBaseUri))
            {
                baseUri = resolvedBaseUri;
                return true;
            }
        }

        var httpPorts = configuration["ASPNETCORE_HTTP_PORTS"];
        if (!string.IsNullOrWhiteSpace(httpPorts))
        {
            var firstPort = httpPorts
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(firstPort)
                && int.TryParse(firstPort, out var port)
                && Uri.TryCreate($"http://localhost:{port}", UriKind.Absolute, out var resolvedPortBaseUri))
            {
                baseUri = resolvedPortBaseUri;
                return true;
            }
        }

        baseUri = null;
        return false;
    }
    private static HealthCheckUiEndpoint[] ResolveHealthCheckUiEndpoints(IConfiguration configuration)
    {
        if (TryGetApplicationBaseUri(configuration, out var applicationBaseUri) && applicationBaseUri is not null)
        {
            return
            [
                new HealthCheckUiEndpoint("Liveness", new Uri(applicationBaseUri, "/health/live").ToString()),
                new HealthCheckUiEndpoint("Readiness", new Uri(applicationBaseUri, "/health/ready").ToString())
            ];
        }

        return configuration.GetSection("HealthChecksUI:HealthChecks")
                   .Get<HealthCheckUiEndpoint[]>()
               ?? [];
    }
}
