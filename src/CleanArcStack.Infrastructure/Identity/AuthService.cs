using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth;
using CleanArcStack.Application.Features.Auth.DTOs;
using CleanArcStack.Domain.Entities;
using CleanArcStack.Infrastructure.Persistence;
using CleanArcStack.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CleanArcStack.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<AppUser> userManager,
    ITokenService tokenService,
    AppDbContext dbContext,
    IOptions<JwtSettings> jwtOptions,
    TimeProvider timeProvider) : IAuthService
{
    private JwtSettings Jwt => jwtOptions.Value;
    public async Task<Result<AuthResponse>> LoginAsync(
        string email, string password, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
            return Result<AuthResponse>.Failure(AuthErrors.InvalidCredentials);

        if (!user.IsActive)
            return Result<AuthResponse>.Failure(AuthErrors.AccountInactive);

        if (await userManager.IsLockedOutAsync(user))
            return Result<AuthResponse>.Failure(AuthErrors.AccountLocked);

        var passwordValid = await userManager.CheckPasswordAsync(user, password);
        if (!passwordValid)
        {
            await userManager.AccessFailedAsync(user);
            return Result<AuthResponse>.Failure(AuthErrors.InvalidCredentials);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        return Result<AuthResponse>.Success(await IssueTokensAsync(user, cancellationToken));
    }

    public async Task<Result<Guid>> RegisterAsync(
        string email, string password, string firstName, string lastName, string role,
        CancellationToken cancellationToken = default)
    {
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
            return Result<Guid>.Failure(AuthErrors.EmailAlreadyExists);

        var user = AppUser.Create(email, firstName, lastName);
        var createResult = await userManager.CreateAsync(user, password);

        if (!createResult.Succeeded)
            return Result<Guid>.Failure(new Error(
                "Auth.RegistrationFailed",
                string.Join("; ", createResult.Errors.Select(e => e.Description))));

        await userManager.AddToRoleAsync(user, role);
        return Result<Guid>.Success(user.Id);
    }

    public async Task<Result<AuthResponse>> RefreshTokenAsync(
        string refreshToken, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.RefreshTokens.Any(rt => rt.Token == refreshToken), cancellationToken);

        if (user is null)
            return Result<AuthResponse>.Failure(AuthErrors.InvalidToken);

        var existingToken = user.GetActiveRefreshToken(refreshToken);
        if (existingToken is null)
            return Result<AuthResponse>.Failure(existingToken is null
                ? AuthErrors.TokenRevoked
                : AuthErrors.TokenExpired);

        // Rotate: revoke old, issue new
        user.RevokeRefreshToken(refreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result<AuthResponse>.Success(await IssueTokensAsync(user, cancellationToken));
    }

    public async Task<Result> RevokeTokenAsync(
        string refreshToken, CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.RefreshTokens.Any(rt => rt.Token == refreshToken), cancellationToken);

        if (user is null)
            return Result.Failure(AuthErrors.InvalidToken);

        user.RevokeRefreshToken(refreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // ── helpers ──────────────────────────────────────────────────────────

    private async Task<AuthResponse> IssueTokensAsync(AppUser user, CancellationToken ct)
    {
        var roles        = await userManager.GetRolesAsync(user);
        var accessToken  = tokenService.GenerateAccessToken(user, roles);
        var refreshToken = tokenService.GenerateRefreshToken();
        var expiry = timeProvider.GetUtcNow().UtcDateTime.AddDays(Jwt.RefreshTokenExpiryDays);

        // Insert the refresh token directly into the DbSet instead of going through
        // AppUser's navigation collection.  This avoids triggering an UPDATE on
        // AspNetUsers and the resulting ConcurrencyStamp conflict that Identity
        // leaves behind after its own SaveChangesAsync calls (e.g. ResetAccessFailedCount).
        var refreshTokenEntity = RefreshToken.Create(refreshToken, expiry, user.Id);
        dbContext.Set<RefreshToken>().Add(refreshTokenEntity);
        await dbContext.SaveChangesAsync(ct);

        return new AuthResponse
        {
            AccessToken  = accessToken,
            TokenType    = "Bearer",
            ExpiresIn    = Jwt.ExpirySeconds,
            RefreshToken = refreshToken,
            UserId       = user.Id,
            Email        = user.Email!,
            FullName     = user.FullName,
            Roles        = roles.ToList()
        };
    }
}

