using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Caching;
using CleanArcStack.Infrastructure.Persistence;
using CleanArcStack.Infrastructure.Settings;
using CleanArcStack.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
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
            .AddCaching(configuration)      // IConnectionMultiplexer burada kayıt olur
            .AddSearch(configuration)
            .AddStorage(configuration)      // MinIO
            .AddObservability(configuration) // OpenTelemetry — AddCaching'den SONRA gelmeli
            .AddResilience()
            .AddHealthMonitoring(configuration);

        return services;
    }

    // ── Persistence ──────────────────────────────────────────────────────────
    private static IServiceCollection AddPersistence(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
                               ?? string.Empty;

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorCodesToAdd: null)));

        return services;
    }

    // ── Identity ─────────────────────────────────────────────────────────────
    private static IServiceCollection AddIdentityServices(
        this IServiceCollection services) => services;

    // ── Auth ─────────────────────────────────────────────────────────────────
    private static IServiceCollection AddAuthServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        return services;
    }

    // ── Messaging (MassTransit + RabbitMQ) ───────────────────────────────────
    private static IServiceCollection AddMessaging(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMQSettings>(configuration.GetSection("RabbitMQ"));
        // MassTransit kaydı entity ve consumer'lar eklenince buraya taşınır.
        return services;
    }

    // ── Caching (Redis) ───────────────────────────────────────────────────────
    private static IServiceCollection AddCaching(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RedisSettings>(configuration.GetSection("Redis"));

        var redisConnection = configuration["Redis:ConnectionString"]
                              ?? "localhost:6379";

        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisConnection));

        services.AddScoped<ICacheService, RedisCacheService>();

        return services;
    }

    // ── Search (Elasticsearch) ────────────────────────────────────────────────
    private static IServiceCollection AddSearch(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ElasticsearchSettings>(configuration.GetSection("Elasticsearch"));
        return services;
    }

    // ── Storage (MinIO) ───────────────────────────────────────────────────────
    private static IServiceCollection AddStorage(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<StorageSettings>(configuration.GetSection("MinIO"));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IStorageService, MinioStorageService>();
        return services;
    }

    // ── Observability (OpenTelemetry) — AddCaching'den SONRA çağrılmalı ──────
    private static IServiceCollection AddObservability(
        this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection("Telemetry").Get<TelemetrySettings>()
                       ?? new TelemetrySettings();

        if (!settings.Enabled)
            return services;

        services.Configure<TelemetrySettings>(configuration.GetSection("Telemetry"));

        services
            .AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(settings.ServiceName, settings.ServiceVersion))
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
                    otlp.Endpoint = new Uri($"{settings.ApmServerUrl!.TrimEnd('/')}/v1/traces");
                    otlp.Protocol = OtlpExportProtocol.HttpProtobuf;

                    if (!string.IsNullOrWhiteSpace(settings.ApmSecretToken))
                        otlp.Headers = $"Authorization=Bearer {settings.ApmSecretToken}";
                }));

        return services;
    }

    // ── Resilience (Polly) ────────────────────────────────────────────────────
    private static IServiceCollection AddResilience(
        this IServiceCollection services) => services;

    // ── Health Checks ─────────────────────────────────────────────────────────
    private static IServiceCollection AddHealthMonitoring(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHealthChecks()
            // Liveness — process sağlığı
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])

            // Readiness — dış bağımlılıklar
            .AddNpgSql(
                configuration.GetConnectionString("DefaultConnection") ?? string.Empty,
                name: "postgres",
                tags: ["ready", "db"])
            .AddRedis(
                configuration["Redis:ConnectionString"] ?? "localhost:6379",
                name: "redis",
                tags: ["ready", "cache"]);

        return services;
    }
}
