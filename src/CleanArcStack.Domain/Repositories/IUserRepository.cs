using CleanArcStack.Domain.Entities;

namespace CleanArcStack.Domain.Repositories;

/// <summary>AppUser aggregate'i için repository arayüzü.</summary>
public interface IUserRepository
{
    /// <summary>Kullanıcıyı ID'ye göre getirir (tracking olmadan).</summary>
    Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Kullanıcıyı e-posta adresine göre getirir.</summary>
    Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Kullanıcıyı refresh token değerine göre, token'ları dahil ederek getirir.</summary>
    Task<AppUser?> GetByRefreshTokenAsync(string refreshToken, CancellationToken ct = default);

    /// <summary>Kullanıcıya ait rolleri getirir.</summary>
    Task<IReadOnlyList<string>> GetRolesAsync(AppUser user, CancellationToken ct = default);

    /// <summary>
    /// Refresh token'ı doğrudan ekler — Identity'nin ConcurrencyStamp çakışmasını
    /// önlemek için navigation property yerine DbSet'e direkt eklenir.
    /// </summary>
    void AddRefreshToken(RefreshToken token);

    /// <summary>EF Core change tracker'a Update olarak işaretler.</summary>
    void Update(AppUser user);
}

