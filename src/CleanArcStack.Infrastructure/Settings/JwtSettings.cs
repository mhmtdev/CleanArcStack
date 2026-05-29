namespace CleanArcStack.Infrastructure.Settings;

public sealed record JwtSettings
{
    public required string Secret { get; init; }
    public required string Issuer { get; init; }
    public required string Audience { get; init; }
    public int ExpirySeconds { get; init; } = 3600;
    public int RefreshTokenExpiryDays { get; init; } = 7;
}

