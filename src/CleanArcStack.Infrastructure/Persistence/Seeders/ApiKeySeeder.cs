using System.Security.Cryptography;
using System.Text;
using CleanArcStack.Domain.Entities;
using CleanArcStack.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanArcStack.Infrastructure.Persistence.Seeders;

public static class ApiKeySeeder
{
    // Seed edilecek client tipleri — her biri için bir key oluşturulur
    private static readonly IReadOnlyList<(string Name, string ClientType)> Clients =
    [
        ("Frontend Web Client", "Frontend"),
        ("Mobile Client",       "Mobile")
    ];

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var repository    = serviceProvider.GetRequiredService<IApiKeyRepository>();
        var unitOfWork    = serviceProvider.GetRequiredService<IUnitOfWork>();
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var logger        = loggerFactory.CreateLogger(nameof(ApiKeySeeder));

        foreach (var (name, clientType) in Clients)
        {
            var exists = await repository.ExistsByClientTypeAsync(clientType);

            if (exists)
            {
                logger.LogDebug(
                    "API key for client type '{ClientType}' already exists — skipping.",
                    clientType);
                continue;
            }

            var rawKey  = GenerateRawKey();
            var keyHash = ComputeHash(rawKey);

            var apiKey = ApiKey.Create(name, keyHash, clientType);
            repository.Add(apiKey);
            await unitOfWork.SaveChangesAsync();

            // ⚠️ Ham key yalnızca burada bir kez loglanır — sonradan geri alınamaz.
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
    public static async Task<IReadOnlyList<ApiKeySeedResult>> RegenerateAsync(
        IApiKeyRepository repository, IUnitOfWork unitOfWork)
    {
        var clientTypes = Clients.Select(c => c.ClientType).ToList();
        var existing = await repository.GetByClientTypesAsync(clientTypes);

        repository.RemoveRange(existing);
        await unitOfWork.SaveChangesAsync();

        var results = new List<ApiKeySeedResult>(Clients.Count);

        foreach (var (name, clientType) in Clients)
        {
            var rawKey  = GenerateRawKey();
            var keyHash = ComputeHash(rawKey);

            var apiKey = ApiKey.Create(name, keyHash, clientType);
            repository.Add(apiKey);
            await unitOfWork.SaveChangesAsync();

            results.Add(new ApiKeySeedResult(name, clientType, rawKey));
        }

        return results;
    }

    /// <summary>URL-safe, kriptografik olarak güvenli 48 byte'lık rastgele key (64 Base64 karakter).</summary>
    private static string GenerateRawKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(48);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    /// <summary>SHA-256 hex string — <c>ApiKeyService.ComputeHash</c> ile eşleşir.</summary>
    private static string ComputeHash(string rawKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

/// <summary>Tek seferlik API key seed sonucu — sadece regenerate anında erişilebilir.</summary>
public sealed record ApiKeySeedResult(string Name, string ClientType, string RawKey);
