using CleanArcStack.API;
using CleanArcStack.API.Middleware;
using CleanArcStack.Application;
using CleanArcStack.Infrastructure;
using CleanArcStack.Infrastructure.Persistence;
using CleanArcStack.Infrastructure.Persistence.Seeders;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Enrichers.Span;
using Serilog.Events;
using Serilog.Sinks.Elasticsearch;

var builder = WebApplication.CreateBuilder(args);

var appUrls = builder.WebHost.GetSetting("urls")
              ?? builder.Configuration["ASPNETCORE_URLS"]
              ?? string.Empty;
var httpsEnabled = appUrls.Contains("https://", StringComparison.OrdinalIgnoreCase);

var secretsPath = FindSecretsDirectory(Directory.GetCurrentDirectory());
if (secretsPath is not null)
    builder.Configuration.AddKeyPerFile(secretsPath, optional: true);
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

static string? FindSecretsDirectory(string startPath)
{
    var dir = new DirectoryInfo(startPath);
    while (dir is not null)
    {
        var candidate = Path.Combine(dir.FullName, ".secrets");
        if (Directory.Exists(candidate))
            return candidate;
        dir = dir.Parent;
    }
    return null;
}

// Serilog
builder.Host.UseSerilog((ctx, lc) =>
{
    lc.ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithSpan(); // Adds TraceId + SpanId from current OTel Activity → log-trace correlation

    var elasticsearchUrl = ctx.Configuration["Elasticsearch:Url"]?.Trim();
    if (string.IsNullOrWhiteSpace(elasticsearchUrl))
        return;

    var indexFormat = ctx.Configuration["Serilog:Elasticsearch:IndexFormat"]?.Trim()
                      ?? "cleanarcstack-tracking-{0:yyyy.MM.dd}";

    var minimumLevelText = ctx.Configuration["Serilog:Elasticsearch:RestrictedToMinimumLevel"]?.Trim();
    var minimumLevel = Enum.TryParse<LogEventLevel>(minimumLevelText, ignoreCase: true, out var parsedMinimumLevel)
        ? parsedMinimumLevel
        : LogEventLevel.Warning;

    var username = ctx.Configuration["Elasticsearch:Username"]?.Trim();
    var password = ctx.Configuration["Elasticsearch:Password"]?.Trim();

    lc.WriteTo.Elasticsearch(new ElasticsearchSinkOptions(new Uri(elasticsearchUrl))
    {
        IndexFormat = indexFormat,
        MinimumLogEventLevel = minimumLevel,
        ModifyConnectionSettings = connectionConfiguration =>
        {
            if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
                connectionConfiguration = connectionConfiguration.BasicAuthentication(username, password);

            return connectionConfiguration;
        }
    });
});

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApi(builder.Configuration);

var app = builder.Build();

// Apply pending EF Core migrations and seed required data on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();

    await RoleSeeder.SeedAsync(scope.ServiceProvider);
    await ApiKeySeeder.SeedAsync(scope.ServiceProvider);
}

// ── Middleware pipeline (sıra önemli — değiştirme) ───────────────────────────
app.UseExceptionHandler();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseCors(CleanArcStack.API.DependencyInjection.CorsPolicyName);

app.UseMiddleware<CorrelationIdMiddleware>();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    ctx.Response.Headers.Append("X-Frame-Options", "DENY");
    ctx.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseMiddleware<ApiKeyMiddleware>();

if (app.Environment.IsDevelopment())
{
    if (httpsEnabled)
        app.UseHttpsRedirection();

    app.MapScalarApiReference(options =>
    {
        options
            .WithTitle("ClenArcStack API")
            .AddPreferredSecuritySchemes("Bearer", "ApiKey")
            .AddHttpAuthentication("Bearer", bearer => bearer.Token = string.Empty)
            .AddApiKeyAuthentication("ApiKey", apiKey => apiKey.Value = string.Empty);
    });
    app.MapOpenApi();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseMiddleware<IdempotencyMiddleware>();

app.MapControllers();

//    / ── Health check endpoints ─────────────────────────────────────────────────
// /health/live  → Docker HEALTHCHECK / Kubernetes liveness probe
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate      = hc => hc.Tags.Contains("live"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
}).AllowAnonymous().DisableRateLimiting();

// /health/ready → Kubernetes readiness probe — tüm dış bağımlılıklar
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate      = hc => hc.Tags.Contains("ready"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
}).AllowAnonymous().DisableRateLimiting();

// /health-ui → görsel izleme panosu
app.MapHealthChecksUI(options =>
{
    options.UIPath      = "/health-ui";
    options.ApiPath     = "/health-ui-api";
}).AllowAnonymous().DisableRateLimiting();

await app.RunAsync();

public partial class Program;
