using CleanArcStack.Domain.Entities;
using CleanArcStack.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace CleanArcStack.Infrastructure.Persistence.Repositories;

internal sealed class ApiKeyRepository(AppDbContext dbContext) : IApiKeyRepository
{
    public async Task<ApiKey?> GetByKeyHashAsync(string keyHash, CancellationToken ct = default)
        => await dbContext.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.KeyHash == keyHash, ct)
            .ConfigureAwait(false);

    public async Task<bool> ExistsByClientTypeAsync(string clientType, CancellationToken ct = default)
        => await dbContext.ApiKeys
            .AsNoTracking()
            .AnyAsync(k => k.ClientType == clientType, ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ApiKey>> GetByClientTypesAsync(
        IReadOnlyList<string> clientTypes, CancellationToken ct = default)
        => await dbContext.ApiKeys
            .Where(k => clientTypes.Contains(k.ClientType))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public void Add(ApiKey apiKey) => dbContext.ApiKeys.Add(apiKey);

    public void Remove(ApiKey apiKey) => dbContext.ApiKeys.Remove(apiKey);

    public void RemoveRange(IEnumerable<ApiKey> apiKeys) => dbContext.ApiKeys.RemoveRange(apiKeys);
}

