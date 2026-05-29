using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
            .AddCaching(configuration)
            .AddSearch(configuration)
            .AddStorage(configuration)
            .AddObservability(configuration)
            .AddResilience()
            .AddHealthMonitoring(configuration);

        return services;
    }

    private static IServiceCollection AddPersistence(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddIdentityServices(
        this IServiceCollection services) => services;

    private static IServiceCollection AddAuthServices(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddMessaging(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddCaching(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddSearch(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddStorage(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddObservability(
        this IServiceCollection services, IConfiguration configuration) => services;

    private static IServiceCollection AddResilience(
        this IServiceCollection services) => services;

    private static IServiceCollection AddHealthMonitoring(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHealthChecks()
            .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(),
                tags: ["live"]);

        return services;
    }
}

