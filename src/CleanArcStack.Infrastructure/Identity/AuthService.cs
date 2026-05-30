using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth;
using CleanArcStack.Application.Features.Auth.DTOs;
using CleanArcStack.Domain.Entities;
using CleanArcStack.Domain.Repositories;
using CleanArcStack.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CleanArcStack.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<AppUser> userManager,
    ITokenService tokenService,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IOptions<JwtSettings> jwtOptions,
    TimeProvider timeProvider) : IAuthService
{
    private JwtSettings Jwt => jwtOptions.Value;

    public async Task<Result<AuthResponse>> LoginAsync(
        string email, string password, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByEmailAsync(email, cancellationToken).ConfigureAwait(false);
        if (user is null)
            return Result<AuthResponse>.Failure(AuthErrors.InvalidCredentials);

        if (!user.IsActive)
            return Result<AuthResponse>.Failure(AuthErrors.AccountInactive);

        if (await userManager.IsLockedOutAsync(user).ConfigureAwait(false))
            return Result<AuthResponse>.Failure(AuthErrors.AccountLocked);

        var passwordValid = await userManager.CheckPasswordAsync(user, password).ConfigureAwait(false);
        if (!passwordValid)
        {
            await userManager.AccessFailedAsync(user).ConfigureAwait(false);
            return Result<AuthResponse>.Failure(AuthErrors.InvalidCredentials);
        }

        await userManager.ResetAccessFailedCountAsync(user).ConfigureAwait(false);

        return Result<AuthResponse>.Success(await IssueTokensAsync(user, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<Guid>> RegisterAsync(
        string email, string password, string firstName, string lastName, string role,
        CancellationToken cancellationToken = default)
    {
        var existing = await userRepository.GetByEmailAsync(email, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return Result<Guid>.Failure(AuthErrors.EmailAlreadyExists);

        var user = AppUser.Create(email, firstName, lastName);
        var createResult = await userManager.CreateAsync(user, password).ConfigureAwait(false);

        if (!createResult.Succeeded)
            return Result<Guid>.Failure(new Error(
                "Auth.RegistrationFailed",
                string.Join("; ", createResult.Errors.Select(e => e.Description))));

        await userManager.AddToRoleAsync(user, role).ConfigureAwait(false);
        return Result<Guid>.Success(user.Id);
    }

    public async Task<Result<AuthResponse>> RefreshTokenAsync(
        string refreshToken, CancellationToken cancellationToken = default)
    {
        var user = await userRepository
            .GetByRefreshTokenAsync(refreshToken, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
            return Result<AuthResponse>.Failure(AuthErrors.InvalidToken);

        var existingToken = user.GetActiveRefreshToken(refreshToken);
        if (existingToken is null)
            return Result<AuthResponse>.Failure(AuthErrors.TokenRevoked);

        if (existingToken.IsExpired)
            return Result<AuthResponse>.Failure(AuthErrors.TokenExpired);

        // Rotate: eski token'ı iptal et, yeni token oluştur
        user.RevokeRefreshToken(refreshToken);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result<AuthResponse>.Success(await IssueTokensAsync(user, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result> RevokeTokenAsync(
        string refreshToken, CancellationToken cancellationToken = default)
    {
        var user = await userRepository
            .GetByRefreshTokenAsync(refreshToken, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
            return Result.Failure(AuthErrors.InvalidToken);

        user.RevokeRefreshToken(refreshToken);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    // ── helpers ──────────────────────────────────────────────────────────

    private async Task<AuthResponse> IssueTokensAsync(AppUser user, CancellationToken ct)
    {
        var roles       = await userRepository.GetRolesAsync(user, ct).ConfigureAwait(false);
        var accessToken = tokenService.GenerateAccessToken(user, roles);
        var newToken    = tokenService.GenerateRefreshToken();
        var expiry      = timeProvider.GetUtcNow().UtcDateTime.AddDays(Jwt.RefreshTokenExpiryDays);

        // Refresh token'ı navigation property yerine doğrudan DbSet'e ekle.
        // Identity'nin kendi SaveChangesAsync çağrılarından kaynaklanan ConcurrencyStamp
        // çakışmasını önlemek için bu yaklaşım kullanılır.
        var refreshTokenEntity = RefreshToken.Create(newToken, expiry, user.Id);
        userRepository.AddRefreshToken(refreshTokenEntity);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

        return new AuthResponse
        {
            AccessToken  = accessToken,
            TokenType    = "Bearer",
            ExpiresIn    = Jwt.ExpirySeconds,
            RefreshToken = newToken,
            UserId       = user.Id,
            Email        = user.Email!,
            FullName     = user.FullName,
            Roles        = [.. roles]
        };
    }
}

