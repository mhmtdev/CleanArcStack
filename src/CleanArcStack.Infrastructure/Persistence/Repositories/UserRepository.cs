using CleanArcStack.Domain.Entities;
using CleanArcStack.Domain.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CleanArcStack.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(
    AppDbContext dbContext,
    UserManager<AppUser> userManager) : IUserRepository
{
    public async Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, ct)
            .ConfigureAwait(false);

    public async Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default)
        => await userManager.FindByEmailAsync(email).ConfigureAwait(false);

    public async Task<AppUser?> GetByRefreshTokenAsync(string refreshToken, CancellationToken ct = default)
        => await dbContext.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(
                u => u.RefreshTokens.Any(rt => rt.Token == refreshToken), ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> GetRolesAsync(AppUser user, CancellationToken ct = default)
    {
        var roles = await userManager.GetRolesAsync(user).ConfigureAwait(false);
        return [.. roles];
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Refresh token'ı navigation property üzerinden değil, doğrudan DbSet'e ekler.
    /// Identity'nin kendi SaveChangesAsync çağrılarından kaynaklanan ConcurrencyStamp
    /// çakışmasını (UPDATE AspNetUsers) önlemek için bu yaklaşım kullanılır.
    /// </remarks>
    public void AddRefreshToken(RefreshToken token)
        => dbContext.Set<RefreshToken>().Add(token);

    public void Update(AppUser user)
        => dbContext.Users.Update(user);
}

