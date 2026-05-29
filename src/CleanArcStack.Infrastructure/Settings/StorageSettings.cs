namespace CleanArcStack.Infrastructure.Settings;

public sealed class StorageSettings
{
    public required string Endpoint { get; init; }
    public required string CdnBaseUrl { get; init; }
    public required string AccessKey { get; init; }
    public required string SecretKey { get; init; }
    public bool UseSSL { get; init; } = false;
    public int PresignedUrlExpiryHours { get; init; } = 1;
}

