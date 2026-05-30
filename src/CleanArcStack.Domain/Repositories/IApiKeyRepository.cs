using CleanArcStack.Domain.Entities;

namespace CleanArcStack.Domain.Repositories;

/// <summary>ApiKey aggregate'i için repository arayüzü.</summary>
public interface IApiKeyRepository
{
    /// <summary>Hash değerine göre API key getirir (tracking olmadan).</summary>
    Task<ApiKey?> GetByKeyHashAsync(string keyHash, CancellationToken ct = default);

    /// <summary>Belirli client type'ı için kayıt var mı kontrol eder.</summary>
    Task<bool> ExistsByClientTypeAsync(string clientType, CancellationToken ct = default);

    /// <summary>Verilen client type listesine ait API key'leri getirir.</summary>
    Task<IReadOnlyList<ApiKey>> GetByClientTypesAsync(
        IReadOnlyList<string> clientTypes, CancellationToken ct = default);

    void Add(ApiKey apiKey);
    void Remove(ApiKey apiKey);
    void RemoveRange(IEnumerable<ApiKey> apiKeys);
}

