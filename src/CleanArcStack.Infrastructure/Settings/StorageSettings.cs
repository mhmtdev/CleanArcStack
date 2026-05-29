namespace CleanArcStack.Infrastructure.Settings;

public sealed class StorageSettings
{
    public required string Endpoint { get; init; }
    public required string CdnBaseUrl { get; init; }
    public required string AccessKey { get; init; }
    public required string SecretKey { get; init; }
    public bool UseSSL { get; init; } = false;
    public string PublicBucket { get; set; } = "cleanarcstack-public";
    public string PrivateBucket { get; set; } = "cleanarcstack-private";
    public int UploadTtlMinutes { get; set; } = 15; // dakika
    public int DownloadTtlMinutes { get; set; } = 60; // dakika
}

