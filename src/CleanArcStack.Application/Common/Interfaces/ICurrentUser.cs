namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>Mevcut kimliği doğrulanmış kullanıcıya erişim sağlar.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    IReadOnlyList<string> Roles { get; }
    bool IsAuthenticated { get; }
    bool IsApiKeyClient { get; }
}

