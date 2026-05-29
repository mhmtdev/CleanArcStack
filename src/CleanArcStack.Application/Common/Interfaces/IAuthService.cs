using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;

namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>
/// Encapsulates Identity-based authentication operations.
/// </summary>
public interface IAuthService
{
    /// <summary>Validates credentials, issues an access + refresh token pair.</summary>
    Task<Result<AuthResponse>> LoginAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Registers a new user account; returns the new user's ID.</summary>
    Task<Result<Guid>> RegisterAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string role,
        CancellationToken cancellationToken = default);

    /// <summary>Validates and rotates the given refresh token.</summary>
    Task<Result<AuthResponse>> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes the given refresh token.</summary>
    Task<Result> RevokeTokenAsync(string refreshToken, CancellationToken cancellationToken = default);
}

