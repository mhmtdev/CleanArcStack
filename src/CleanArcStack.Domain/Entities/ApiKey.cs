using CleanArcStack.Domain.Common;

namespace CleanArcStack.Domain.Entities;

public sealed class ApiKey : BaseEntity
{
    public string Name { get; private set; } = string.Empty;
    public string KeyHash { get; private set; } = string.Empty;   // SHA-256 hash — never raw
    public string ClientType { get; private set; } = string.Empty; // e.g. Dashboard, Mobile
    public bool IsActive { get; private set; } = true;
    public DateTime? ExpiresAt { get; private set; }

    public bool IsExpired => ExpiresAt.HasValue && DateTime.UtcNow > ExpiresAt.Value;
    public bool IsValid => IsActive && !IsExpired;

    public static ApiKey Create(string name, string keyHash, string clientType, DateTime? expiresAt = null) => new()
    {
        Name = name,
        KeyHash = keyHash,
        ClientType = clientType,
        ExpiresAt = expiresAt
    };

    public void Revoke() => IsActive = false;
}

