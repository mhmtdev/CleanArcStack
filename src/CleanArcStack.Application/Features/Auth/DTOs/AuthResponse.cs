namespace CleanArcStack.Application.Features.Auth.DTOs;

public sealed record AuthResponse
{
    public required string AccessToken { get; init; }
    public required string TokenType { get; init; } = "Bearer";
    public required int ExpiresIn { get; init; }      // seconds
    public required string RefreshToken { get; init; } // returned for cookie setting — not stored in body from controller
    public required Guid UserId { get; init; }
    public required string Email { get; init; }
    public required string FullName { get; init; }
    public required IReadOnlyList<string> Roles { get; init; }
}

