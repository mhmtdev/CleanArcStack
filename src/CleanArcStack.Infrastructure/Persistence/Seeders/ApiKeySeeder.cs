using System.Security.Cryptography;
using System.Text;
using CleanArcStack.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanArcStack.Infrastructure.Persistence.Seeders;

public static class ApiKeySeeder
{
    // Client types to seed — one key per entry
    private static readonly IReadOnlyList<(string Name, string ClientType)> Clients =
    [
        ("Frontend Web Client", "Frontend"),
        ("Mobile Client",       "Mobile")
    ];

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var dbContext     = serviceProvider.GetRequiredService<AppDbContext>();
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var logger        = loggerFactory.CreateLogger(nameof(ApiKeySeeder));

        foreach (var (name, clientType) in Clients)
        {
            var exists = await dbContext.ApiKeys
                .AsNoTracking()
                .AnyAsync(k => k.ClientType == clientType);

            if (exists)
            {
                logger.LogDebug(
                    "API key for client type '{ClientType}' already exists — skipping.",
                    clientType);
                continue;
            }

            var rawKey = GenerateRawKey();
            var keyHash = ComputeHash(rawKey);

            var apiKey = ApiKey.Create(name, keyHash, clientType);

            dbContext.ApiKeys.Add(apiKey);
            await dbContext.SaveChangesAsync();

            // ⚠️ Raw key is logged ONCE here — it is unrecoverable after this point.
            logger.LogWarning(
                "API key seeded for '{ClientType}'. " +
                "COPY THIS KEY NOW — it will never be shown again. " +
                "Key: {RawKey}",
                clientType,
                rawKey);
        }
    }

    /// <summary>
    /// Development-only: mevcut seed key'lerini siler ve yenilerini oluşturur.
    /// Ham key değerlerini döndürür — yalnızca bu çağrı sırasında erişilebilir.
    /// </summary>
    public static async Task<IReadOnlyList<ApiKeySeedResult>> RegenerateAsync(AppDbContext dbContext)
    {
        var clientTypes = Clients.Select(c => c.ClientType).ToList();
        var existing = await dbContext.ApiKeys
            .Where(k => clientTypes.Contains(k.ClientType))
            .ToListAsync();

        dbContext.ApiKeys.RemoveRange(existing);
        await dbContext.SaveChangesAsync();

        var results = new List<ApiKeySeedResult>(Clients.Count);

        foreach (var (name, clientType) in Clients)
        {
            var rawKey  = GenerateRawKey();
            var keyHash = ComputeHash(rawKey);

            var apiKey = ApiKey.Create(name, keyHash, clientType);
            dbContext.ApiKeys.Add(apiKey);
            await dbContext.SaveChangesAsync();

            results.Add(new ApiKeySeedResult(name, clientType, rawKey));
        }

        return results;
    }

    /// <summary>Generates a URL-safe, cryptographically secure 48-byte random key (64 Base64 chars).</summary>
    private static string GenerateRawKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(48);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    /// <summary>SHA-256 hex string — matches <c>ApiKeyService.ComputeHash</c>.</summary>
    private static string ComputeHash(string rawKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

/// <summary>Tek seferlik API key seed sonucu — sadece regenerate anında erişilebilir.</summary>
public sealed record ApiKeySeedResult(string Name, string ClientType, string RawKey);
