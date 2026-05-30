using System.Text;
using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Domain.Entities;
using CleanArcStack.Domain.Repositories;
using CleanArcStack.Infrastructure.Caching;
using CleanArcStack.Infrastructure.Identity;
using CleanArcStack.Infrastructure.Persistence;
using CleanArcStack.Infrastructure.Persistence.Repositories;
using CleanArcStack.Infrastructure.Search;
using CleanArcStack.Infrastructure.Settings;
using CleanArcStack.Infrastructure.Storage;
using Elastic.Clients.Elasticsearch;
using MassTransit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

namespace CleanArcStack.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddPersistence(configuration)
            .AddIdentityServices()
            .AddAuthServices(configuration)
            .AddMessaging(configuration)
            .AddCaching(configuration)       // IConnectionMultiplexer burada kayıt olur
            .AddSearch(configuration)
            .AddStorage(configuration)       // MinIO
            .AddObservability(configuration) // OpenTelemetry — AddCaching'den SONRA gelmeli
            .AddHealthMonitoring(configuration);

        return services;
    }

    // ── Persistence ──────────────────────────────────────────────────────────
    private static IServiceCollection AddPersistence(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = RequireConnectionString(configuration, "DefaultConnection");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    // Polly v8 (Microsoft.Extensions.Http.Resilience) dış HTTP servisleri için
                    // kullanılır. Veritabanı direnci EF Core'un kendi retry mekanizması ile sağlanır.
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorCodesToAdd: null)));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();

        return services;
    }

    // ── Identity ─────────────────────────────────────────────────────────────
    private static IServiceCollection AddIdentityServices(this IServiceCollection services)
    {
        services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
            {
                options.Password.RequireDigit           = true;
                options.Password.RequireLowercase       = true;
                options.Password.RequireUppercase       = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequiredLength         = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan  = TimeSpan.FromMinutes(15);
                options.User.RequireUniqueEmail         = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddMemoryCache();
        services.AddHttpContextAccessor();

        return services;
    }

    // ── Auth ─────────────────────────────────────────────────────────────────
    private static IServiceCollection AddAuthServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Kayıt zamanında doğrulama için eagerly bağla; IOptions<JwtSettings> olarak da kayıt edilir.
        var jwt = BindRequired<JwtSettings>(services, configuration, "Jwt");

        if (string.IsNullOrWhiteSpace(jwt.Secret) || jwt.Secret.Trim().Length < 32)
            throw new InvalidOperationException(
                "JWT gizli anahtarı en az 32 karakter olacak şekilde yapılandırılmalıdır.");

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme    = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer           = true,
                    ValidateAudience         = true,
                    ValidateLifetime         = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer              = jwt.Issuer.Trim(),
                    ValidAudience            = jwt.Audience.Trim(),
                    IssuerSigningKey         = new SymmetricSecurityKey(
                                                  Encoding.UTF8.GetBytes(jwt.Secret.Trim())),
                    ClockSkew                = TimeSpan.Zero
                };
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthHandler>(
                ApiKeyAuthHandler.SchemeName, _ => { });

        services.AddAuthorizationBuilder()
            .AddPolicy("JwtOrApiKey", policy =>
                policy.AddAuthenticationSchemes(
                          JwtBearerDefaults.AuthenticationScheme,
                          ApiKeyAuthHandler.SchemeName)
                      .RequireAuthenticatedUser())
            .AddPolicy("AdminOnly",  policy => policy.RequireRole("Admin"))
            .AddPolicy("MobileOnly", policy =>
                policy.AddAuthenticationSchemes(ApiKeyAuthHandler.SchemeName)
                      .RequireClaim("client_type", "MobileIos", "MobileAndroid"));

        return services;
    }

    // ── Messaging (MassTransit + RabbitMQ) ───────────────────────────────────
    private static IServiceCollection AddMessaging(
        this IServiceCollection services, IConfiguration configuration)
    {
        var mq = BindRequired<RabbitMQSettings>(services, configuration, "RabbitMQ");

        services.AddMassTransit(x =>
        {
            x.SetKebabCaseEndpointNameFormatter();
            // Assembly scan: consumers + ConsumerDefinition<T> otomatik alınır
            x.AddConsumers(typeof(DependencyInjection).Assembly);

            x.AddEntityFrameworkOutbox<AppDbContext>(o =>
            {
                o.UsePostgres();
                o.UseBusOutbox();
            });

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(mq.Host, mq.VirtualHost, h =>
                {
                    h.Username(mq.Username);
                    h.Password(mq.Password);
                });

                cfg.UseMessageRetry(r => r.Exponential(5,
                    TimeSpan.FromSeconds(1),
                    TimeSpan.FromSeconds(30),
                    TimeSpan.FromSeconds(5)));

                cfg.ConfigureEndpoints(ctx);
            });
        });

        return services;
    }

    // ── Caching (Redis) ───────────────────────────────────────────────────────
    private static IServiceCollection AddCaching(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Redis, ASP.NET Core standart ConnectionStrings bölümünden okunur.
        var connectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(connectionString);
            // Servis geçici olarak erişilemezse çökme; arka planda yeniden bağlan.
            // Özellikle local dev'de servis sırasıyla başlarken kritik.
            options.AbortOnConnectFail = false;
            options.ConnectRetry       = 5;
            options.ReconnectRetryPolicy = new ExponentialRetry(
                deltaBackOffMilliseconds: 1_000,
                maxDeltaBackOffMilliseconds: 30_000);
            return ConnectionMultiplexer.Connect(options);
        });

        services.AddScoped<ICacheService, RedisCacheService>();

        return services;
    }

    // ── Search (Elasticsearch) ────────────────────────────────────────────────
    private static IServiceCollection AddSearch(
        this IServiceCollection services, IConfiguration configuration)
    {
        var es = BindRequired<ElasticsearchSettings>(services, configuration, "Elasticsearch");

        services.AddSingleton(_ =>
        {
            var clientSettings = new ElasticsearchClientSettings(new Uri(es.Url));

            if (es.HasCredentials)
                clientSettings.Authentication(
                    new Elastic.Transport.BasicAuthentication(es.Username!, es.Password!));

            return new ElasticsearchClient(clientSettings);
        });

        services.AddScoped<ISearchService, ElasticsearchService>();

        return services;
    }

    // ── Storage (MinIO) ───────────────────────────────────────────────────────
    private static IServiceCollection AddStorage(
        this IServiceCollection services, IConfiguration configuration)
    {
        BindRequired<StorageSettings>(services, configuration, "MinIO");
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IStorageService, MinioStorageService>();
        return services;
    }

    // ── Observability (OpenTelemetry) — AddCaching'den SONRA çağrılmalı ──────
    private static IServiceCollection AddObservability(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Telemetry opsiyonel — section eksikse veya ApmServerUrl boşsa atla.
        var telemetry = configuration.GetSection("Telemetry").Get<TelemetrySettings>()
                        ?? new TelemetrySettings();

        if (!telemetry.Enabled)
            return services;

        services.Configure<TelemetrySettings>(configuration.GetSection("Telemetry"));

        services
            .AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(telemetry.ServiceName, telemetry.ServiceVersion))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(opt =>
                {
                    opt.RecordException = true;
                    opt.Filter = ctx =>
                        !ctx.Request.Path.StartsWithSegments("/health") &&
                        !ctx.Request.Path.StartsWithSegments("/metrics");
                })
                .AddHttpClientInstrumentation(opt => opt.RecordException = true)
                .AddEntityFrameworkCoreInstrumentation()
                .AddSource("MassTransit")
                .AddRedisInstrumentation() // IConnectionMultiplexer'ı DI'dan çözer
                .AddOtlpExporter(otlp =>
                {
                    // SDK /v1/traces'i otomatik EKLEMEZ — tam URL gerekli
                    otlp.Endpoint = new Uri($"{telemetry.ApmServerUrl!.TrimEnd('/')}/v1/traces");
                    otlp.Protocol = OtlpExportProtocol.HttpProtobuf;

                    if (!string.IsNullOrWhiteSpace(telemetry.ApmSecretToken))
                        otlp.Headers = $"Authorization=Bearer {telemetry.ApmSecretToken}";
                }));


        return services;
    }

    // ── Health Checks ─────────────────────────────────────────────────────────
    private static IServiceCollection AddHealthMonitoring(
        this IServiceCollection services, IConfiguration configuration)
    {
        var pgConnectionString   = RequireConnectionString(configuration, "DefaultConnection");
        var redisConnectionString = configuration.GetConnectionString("Redis") ?? "localhost:6379";
        var es = configuration.GetSection("Elasticsearch").Get<ElasticsearchSettings>()
                 ?? new ElasticsearchSettings { Url = "http://localhost:9200" };

        services.AddHttpClient("elasticsearch-health", client =>
        {
            client.BaseAddress = new Uri(es.Url);
            client.Timeout     = TimeSpan.FromSeconds(5);

            if (es.HasCredentials)
            {
                var credentials = Convert.ToBase64String(
                    System.Text.Encoding.ASCII.GetBytes($"{es.Username}:{es.Password}"));
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
            }
        });

        services.AddHealthChecks()
            // Liveness: uygulamanın kendisi ayakta mı?
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])

            // Readiness: tüm dış bağımlılıklar hazır mı?
            .AddNpgSql(
                pgConnectionString,
                name:    "postgres",
                tags:    ["ready", "db"],
                timeout: TimeSpan.FromSeconds(5))

            .AddRedis(
                redisConnectionString,
                name:    "redis",
                tags:    ["ready", "cache"],
                timeout: TimeSpan.FromSeconds(3))

            .AddCheck(
                name:  "rabbitmq",
                check: () => HealthCheckResult.Healthy(),
                tags:  ["ready", "messaging"])

            .AddCheck<ElasticsearchHealthCheck>(
                name:          "elasticsearch",
                failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded,
                tags:          ["ready", "search"],
                timeout:       TimeSpan.FromSeconds(5))

            .AddCheck<StorageHealthCheck>(
                name:    "minio",
                tags:    ["ready", "storage"],
                timeout: TimeSpan.FromSeconds(5));

        return services;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Verilen configuration bölümünü <typeparamref name="T"/> olarak bağlar,
    /// bölüm eksik veya boşsa <see cref="InvalidOperationException"/> fırlatır ve
    /// <see cref="IOptions{T}"/> erişimi için <c>Configure&lt;T&gt;</c> kaydeder.
    /// </summary>
    private static T BindRequired<T>(
        IServiceCollection services,
        IConfiguration configuration,
        string section) where T : class
    {
        var bound = configuration.GetSection(section).Get<T>()
            ?? throw new InvalidOperationException(
                $"'{section}' yapılandırma bölümü eksik veya geçersiz. " +
                $"Gerekli alanların doldurulduğundan emin olun.");

        services.Configure<T>(configuration.GetSection(section));
        return bound;
    }

    /// <summary>
    /// <c>ConnectionStrings</c> bölümünden verilen bağlantı dizesini alır;
    /// eksik veya boşsa <see cref="InvalidOperationException"/> fırlatır.
    /// </summary>
    private static string RequireConnectionString(IConfiguration configuration, string name)
    {
        var value = configuration.GetConnectionString(name)?.Trim();
        if (!string.IsNullOrWhiteSpace(value))
            return value;

        throw new InvalidOperationException(
            $"ConnectionStrings:'{name}' yapılandırılmamış.");
    }
}
