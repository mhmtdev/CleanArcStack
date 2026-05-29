namespace CleanArcStack.Domain.Entities;

public sealed class RefreshToken
{
    private RefreshToken() { } // EF Core

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Token { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public bool IsRevoked { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public Guid AppUserId { get; private set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsActive => !IsRevoked && !IsExpired;

    public static RefreshToken Create(string token, DateTime expiresAt) => new()
    {
        Token = token,
        ExpiresAt = expiresAt
    };

    /// <summary>Creates a token that is directly associated with the given user (bypasses navigation).</summary>
    public static RefreshToken Create(string token, DateTime expiresAt, Guid appUserId) => new()
    {
        Token = token,
        ExpiresAt = expiresAt,
        AppUserId = appUserId
    };

    public void Revoke() => IsRevoked = true;
}

