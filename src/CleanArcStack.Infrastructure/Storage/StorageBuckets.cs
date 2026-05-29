namespace CleanArcStack.Infrastructure.Storage;

/// <summary>
/// Bucket adı sabitleri — magic string kullanmamak için.
/// Command handler'larında direkt bu sabitler kullanılır.
/// Örnek: StorageBuckets.Public, StorageBuckets.Private
/// </summary>
public static class StorageBuckets
{
    public const string Public  = "cleanarcstack-public";
    public const string Private = "cleanarcstack-private";
}

/// <summary>
/// Entity türü sabitleri — object key prefix'leri için.
/// Örnek: StorageEntityTypes.Profile → "profiles/userId/uuidv7.jpg"
/// </summary>
public static class StorageEntityTypes
{
    public const string Profile   = "profiles";
    public const string Child     = "children";
    public const string Document  = "documents";
    public const string Report    = "reports";
    public const string Attendance = "attendance";
}

/// <summary>
/// İzin verilen MIME türleri — upload doğrulaması için.
/// </summary>
public static class StorageContentTypes
{
    public static readonly IReadOnlyCollection<string> Images =
    [
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif"
    ];

    public static readonly IReadOnlyCollection<string> Documents =
    [
        "application/pdf",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
    ];

    public static readonly IReadOnlyCollection<string> All =
    [
        .. Images,
        .. Documents
    ];
}
