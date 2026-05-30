using CleanArcStack.Domain.Entities;
using System.Security.Claims;

namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>
/// Generates and validates JWT access tokens and refresh tokens.
/// </summary>
public interface ITokenService
{
    /// <summary>Generates a signed JWT access token for the given user and roles.</summary>
    string GenerateAccessToken(AppUser user, IReadOnlyList<string> roles);

    /// <summary>Generates a cryptographically random refresh token string.</summary>
    string GenerateRefreshToken();

    /// <summary>
    /// Extracts a <see cref="ClaimsPrincipal"/> from an expired (but otherwise valid) access token.
    /// Returns null if the token is structurally invalid.
    /// </summary>
    ClaimsPrincipal? GetPrincipalFromExpiredToken(string token);
}

