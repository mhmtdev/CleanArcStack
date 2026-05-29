using System.Security.Cryptography;
using System.Text;
using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CleanArcStack.Infrastructure.Identity;

public sealed class ApiKeyService(AppDbContext dbContext, IMemoryCache cache) : IApiKeyService
{
    private const string NegativeCachePrefix = "apikey:invalid:";
    private static readonly TimeSpan NegativeCacheDuration = TimeSpan.FromMinutes(5);

    public async Task<bool> ValidateAsync(string rawKey, CancellationToken cancellationToken = default)
    {
        var hash = ComputeHash(rawKey);

        // Negative cache — prevent DB hammering on invalid keys
        if (cache.TryGetValue(NegativeCachePrefix + hash, out _))
            return false;

        var apiKey = await dbContext.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.KeyHash == hash, cancellationToken);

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
        var apiKey = await dbContext.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.KeyHash == hash, cancellationToken);

        return apiKey?.IsValid == true ? apiKey.ClientType : null;
    }

    private static string ComputeHash(string rawKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}

