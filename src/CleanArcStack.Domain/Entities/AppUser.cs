using Microsoft.AspNetCore.Identity;

namespace CleanArcStack.Domain.Entities;

/// <summary>Application user extending ASP.NET Core Identity.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; private set; }

    private readonly List<RefreshToken> _refreshTokens = [];
    public IReadOnlyList<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    public string FullName => $"{FirstName} {LastName}".Trim();

    public static AppUser Create(string email, string firstName, string lastName) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = email,
        Email = email,
        FirstName = firstName,
        LastName = lastName,
        IsActive = true
    };

    public void AddRefreshToken(string token, DateTime expiresAt)
        => _refreshTokens.Add(RefreshToken.Create(token, expiresAt));

    public RefreshToken? GetActiveRefreshToken(string token)
        => _refreshTokens.FirstOrDefault(rt => rt.Token == token && rt.IsActive);

    public void RevokeRefreshToken(string token)
        => _refreshTokens.FirstOrDefault(rt => rt.Token == token)?.Revoke();

    public void RevokeAllRefreshTokens()
        => _refreshTokens.ForEach(rt => rt.Revoke());

    public void Activate() { IsActive = true; UpdatedAt = DateTime.UtcNow; }
    public void Deactivate() { IsActive = false; UpdatedAt = DateTime.UtcNow; }
    public void UpdateProfile(string firstName, string lastName)
    {
        FirstName = firstName;
        LastName = lastName;
        UpdatedAt = DateTime.UtcNow;
    }
}

