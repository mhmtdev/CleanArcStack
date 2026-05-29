using CleanArcStack.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanArcStack.Infrastructure.Persistence.Seeders;

public static class RoleSeeder
{
    private static readonly IReadOnlyList<string> Roles =
    [
        UserRole.Admin,
        UserRole.User
    ];

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger(nameof(RoleSeeder));

        foreach (var roleName in Roles)
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                logger.LogDebug("Role '{RoleName}' already exists — skipping.", roleName);
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole<Guid>
            {
                Id             = Guid.NewGuid(),
                Name           = roleName,
                NormalizedName = roleName.ToUpperInvariant()
            });

            if (result.Succeeded)
                logger.LogInformation("Role '{RoleName}' created successfully.", roleName);
            else
                logger.LogError(
                    "Failed to create role '{RoleName}': {Errors}",
                    roleName,
                    string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }
}


