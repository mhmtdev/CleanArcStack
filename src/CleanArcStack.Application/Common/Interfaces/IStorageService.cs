namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>
/// Presigned URL tabanlı nesne depolama servisi soyutlaması.
/// Upload / download operasyonları için <see cref="PresignedUrlResult"/> döner;
/// sunucu taraflı yüklemeler için <see cref="UploadAsync"/> kullanılır.
/// </summary>
public interface IStorageService
{
    /// <summary>
    /// İstemcinin doğrudan MinIO'ya yükleyebilmesi için süreli bir PUT URL üretir.
    /// </summary>
    Task<PresignedUrlResult> GenerateUploadUrlAsync(
        string bucket,
        string objectKey,
        string contentType,
        TimeSpan? ttl = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Private bucket'taki bir nesne için süreli GET URL üretir.
    /// Aynı key'e yapılan tekrar çağrılar Redis cache'ten döner.
    /// </summary>
    Task<PresignedUrlResult> GenerateDownloadUrlAsync(
        string bucket,
        string objectKey,
        TimeSpan? ttl = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Public bucket'taki bir nesne için doğrudan CDN URL'si döner; presigning gerekmez.
    /// </summary>
    Task<string> GetPublicUrlAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sunucu tarafından bir stream'i doğrudan belirtilen bucket'a yükler.
    /// </summary>
    Task UploadAsync(
        string bucket,
        string objectKey,
        Stream data,
        string contentType,
        long size,
        IReadOnlyDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Belirtilen bucket'tan bir nesneyi siler ve varsa download cache girişini temizler.
    /// </summary>
    Task DeleteObjectAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Nesnenin belirtilen bucket'ta var olup olmadığını döner.
    /// </summary>
    Task<bool> ObjectExistsAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Nesnenin boyut, content-type ve son değiştirilme tarihi gibi meta verilerini döner.
    /// Nesne yoksa <c>null</c> döner.
    /// </summary>
    Task<StorageObjectMetadata?> GetObjectMetadataAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bir nesneyi kaynak bucket'tan hedef bucket'a kopyalar.
    /// </summary>
    Task CopyObjectAsync(
        string sourceBucket,
        string sourceKey,
        string destinationBucket,
        string destinationKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bucket'ın var olmadığı durumda oluşturur. Uygulama başlangıcında çağrılır.
    /// </summary>
    Task EnsureBucketExistsAsync(string bucket, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tutarlı object key üretici: <c>{entityType}/{entityId}/{uuidv7}{extension}</c>
    /// </summary>
    string GenerateObjectKey(string entityType, string entityId, string fileExtension);
}

/// <summary>
/// Presigned URL sonucu.
/// </summary>
/// <param name="Url">İstemciye döndürülecek tam URL (CDN hostname dahil).</param>
/// <param name="ObjectKey">Depolama içindeki nesne anahtarı.</param>
/// <param name="ExpiresAt">URL'nin geçerlilik bitiş zamanı.</param>
public sealed record PresignedUrlResult(
    string Url,
    string ObjectKey,
    DateTimeOffset ExpiresAt);

/// <summary>
/// Depolama nesnesi meta verisi.
/// </summary>
/// <param name="ObjectKey">Nesne anahtarı.</param>
/// <param name="Size">Nesne büyüklüğü (byte).</param>
/// <param name="ContentType">MIME tipi.</param>
/// <param name="LastModified">Son değiştirilme zamanı.</param>
/// <param name="UserMetadata">Kullanıcı tanımlı meta veri alanları.</param>
public sealed record StorageObjectMetadata(
    string ObjectKey,
    long Size,
    string ContentType,
    DateTimeOffset LastModified,
    IReadOnlyDictionary<string, string> UserMetadata);
