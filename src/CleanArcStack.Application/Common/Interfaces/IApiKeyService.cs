namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>
/// Validates API keys provided via the X-Api-Key HTTP header.
/// Uses a negative cache (5 min) to prevent DB hammering on invalid keys.
/// </summary>
public interface IApiKeyService
{
    /// <summary>Returns true when the key exists, is active, and is not expired.</summary>
    Task<bool> ValidateAsync(string rawKey, CancellationToken cancellationToken = default);

    /// <summary>Returns the client-type label associated with a valid key, or null.</summary>
    Task<string?> GetClientTypeAsync(string rawKey, CancellationToken cancellationToken = default);
}

