using System.Security.Cryptography;
using System.Text;
using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Domain.Repositories;
using Microsoft.Extensions.Caching.Memory;

namespace CleanArcStack.Infrastructure.Identity;

public sealed class ApiKeyService(IApiKeyRepository apiKeyRepository, IMemoryCache cache) : IApiKeyService
{
    private const string NegativeCachePrefix = "apikey:invalid:";
    private static readonly TimeSpan NegativeCacheDuration = TimeSpan.FromMinutes(5);

    public async Task<bool> ValidateAsync(string rawKey, CancellationToken cancellationToken = default)
    {
        var hash = ComputeHash(rawKey);

        // Negative cache — geçersiz anahtarlar için DB'ye tekrar sorgu atmayı önler
        if (cache.TryGetValue(NegativeCachePrefix + hash, out _))
            return false;

        var apiKey = await apiKeyRepository
            .GetByKeyHashAsync(hash, cancellationToken)
            .ConfigureAwait(false);

        if (apiKey is null || !apiKey.IsValid)
        {
            cache.Set(NegativeCachePrefix + hash, true, NegativeCacheDuration);
            return false;
        }

        return true;
    }

    public async Task<string?> GetClientTypeAsync(string rawKey, CancellationToken cancellationToken = default)
    {
        var hash = ComputeHash(rawKey);
        var apiKey = await apiKeyRepository
            .GetByKeyHashAsync(hash, cancellationToken)
            .ConfigureAwait(false);

        return apiKey?.IsValid == true ? apiKey.ClientType : null;
    }

    private static string ComputeHash(string rawKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

