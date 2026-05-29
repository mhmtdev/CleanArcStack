using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;

namespace CleanArcStack.Infrastructure.Storage;

/// <summary>
/// MinIO S3-uyumlu nesne depolama servisi.
///
/// İki ayrı client kullanır:
/// - _managementClient  → iç ağ MinIO endpoint'i (stat, delete, upload, bucket yönetimi)
/// - _presignedClient   → CDN base URL (presigned URL hesaplaması — sadece URL üretimi, ağ çağrısı yapmaz)
///
/// Presigned download URL'leri Redis'te TTL−60s ile önbelleğe alınır.
/// </summary>
internal sealed class MinioStorageService(
    IOptions<StorageSettings> options,
    ICacheService cache,
    TimeProvider timeProvider,
    ILogger<MinioStorageService> logger) : IStorageService
{
    private readonly StorageSettings _settings = options.Value;

    // İç ağ bağlantısı — yönetim işlemleri
    private readonly IMinioClient _managementClient = BuildManagementClient(options.Value);

    // CDN endpoint'li client — yalnızca presigned URL üretimi için (ağ bağlantısı yapmaz)
    private readonly IMinioClient _presignedClient = BuildPresignedClient(options.Value);

    // Redis cache key prefix'leri
    private const string DownloadCachePrefix = "storage:download:";

    // ─── Presigned Upload URL ─────────────────────────────────────────────────

    public async Task<PresignedUrlResult> GenerateUploadUrlAsync(
        string bucket,
        string objectKey,
        string contentType,
        TimeSpan? ttl = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        var expirySeconds = (int)(ttl ?? TimeSpan.FromMinutes(_settings.UploadTtlMinutes)).TotalSeconds;
        var expiresAt     = timeProvider.GetUtcNow().AddSeconds(expirySeconds);

        var args = new PresignedPutObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithExpiry(expirySeconds);

        var url = await _presignedClient.PresignedPutObjectAsync(args).ConfigureAwait(false);

        logger.LogInformation(
            "Presigned upload URL üretildi. Bucket: {Bucket}, ObjectKey: {ObjectKey}, TTL: {ExpirySeconds}s",
            bucket, objectKey, expirySeconds);

        return new PresignedUrlResult(url, objectKey, expiresAt);
    }

    // ─── Presigned Download URL (Redis cache destekli) ───────────────────────

    public async Task<PresignedUrlResult> GenerateDownloadUrlAsync(
        string bucket,
        string objectKey,
        TimeSpan? ttl = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var ttlSpan       = ttl ?? TimeSpan.FromMinutes(_settings.DownloadTtlMinutes);
        var expirySeconds = (int)ttlSpan.TotalSeconds;
        var cacheKey      = $"{DownloadCachePrefix}{bucket}:{objectKey}";

        // Redis cache kontrolü — TTL dolmadan 60s önce yenilenir
        var cached = await cache.GetAsync<PresignedUrlResult>(cacheKey, cancellationToken).ConfigureAwait(false);
        if (cached is not null && cached.ExpiresAt > timeProvider.GetUtcNow().AddSeconds(60))
        {
            logger.LogDebug("Presigned download URL cache'ten döndürüldü. Key: {CacheKey}", cacheKey);
            return cached;
        }

        var expiresAt = timeProvider.GetUtcNow().AddSeconds(expirySeconds);

        var args = new PresignedGetObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithExpiry(expirySeconds);

        var url = await _presignedClient.PresignedGetObjectAsync(args).ConfigureAwait(false);

        var result = new PresignedUrlResult(url, objectKey, expiresAt);

        // TTL − 60s ile önbelleğe al
        var cacheTtl = ttlSpan.Subtract(TimeSpan.FromSeconds(60));
        if (cacheTtl > TimeSpan.Zero)
            await cache.SetAsync(cacheKey, result, cacheTtl, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Presigned download URL üretildi. Bucket: {Bucket}, ObjectKey: {ObjectKey}, TTL: {ExpirySeconds}s",
            bucket, objectKey, expirySeconds);

        return result;
    }

    // ─── Public URL (CDN — presigning gerekmez) ───────────────────────────────

    public Task<string> GetPublicUrlAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var baseUrl = _settings.CdnBaseUrl.TrimEnd('/');
        var url     = $"{baseUrl}/{bucket}/{objectKey}";

        return Task.FromResult(url);
    }

    // ─── Sunucu Taraflı Upload (stream) ──────────────────────────────────────

    public async Task UploadAsync(
        string bucket,
        string objectKey,
        Stream data,
        string contentType,
        long size,
        IReadOnlyDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentNullException.ThrowIfNull(data);

        var args = new PutObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithStreamData(data)
            .WithObjectSize(size)
            .WithContentType(contentType);

        if (metadata is not null)
        {
            foreach (var (key, value) in metadata)
                args = args.WithHeaders(new Dictionary<string, string> { [key] = value });
        }

        await _managementClient.PutObjectAsync(args, cancellationToken).ConfigureAwait(false);

        // Mevcut download cache girişini geçersiz kıl
        await InvalidateDownloadCacheAsync(bucket, objectKey, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Nesne yüklendi. Bucket: {Bucket}, ObjectKey: {ObjectKey}, ContentType: {ContentType}, Size: {Size}",
            bucket, objectKey, contentType, size);
    }

    // ─── Nesne Silme ─────────────────────────────────────────────────────────

    public async Task DeleteObjectAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var args = new RemoveObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey);

        await _managementClient.RemoveObjectAsync(args, cancellationToken).ConfigureAwait(false);

        // Download cache'i temizle
        await InvalidateDownloadCacheAsync(bucket, objectKey, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Nesne silindi. Bucket: {Bucket}, ObjectKey: {ObjectKey}", bucket, objectKey);
    }

    // ─── Nesne Varlık Kontrolü ────────────────────────────────────────────────

    public async Task<bool> ObjectExistsAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            var args = new StatObjectArgs()
                .WithBucket(bucket)
                .WithObject(objectKey);

            await _managementClient.StatObjectAsync(args, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (ObjectNotFoundException)
        {
            return false;
        }
        catch (BucketNotFoundException)
        {
            return false;
        }
    }

    // ─── Nesne Meta Verisi ────────────────────────────────────────────────────

    public async Task<StorageObjectMetadata?> GetObjectMetadataAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            var args = new StatObjectArgs()
                .WithBucket(bucket)
                .WithObject(objectKey);

            var stat = await _managementClient.StatObjectAsync(args, cancellationToken).ConfigureAwait(false);

            return new StorageObjectMetadata(
                ObjectKey:    objectKey,
                Size:         stat.Size,
                ContentType:  stat.ContentType,
                LastModified: stat.LastModified != default
                    ? new DateTimeOffset(stat.LastModified, TimeSpan.Zero)
                    : timeProvider.GetUtcNow(),
                UserMetadata: stat.MetaData is not null
                    ? stat.MetaData.AsReadOnly()
                    : new Dictionary<string, string>().AsReadOnly());
        }
        catch (ObjectNotFoundException)
        {
            return null;
        }
        catch (BucketNotFoundException)
        {
            return null;
        }
    }

    // ─── Nesne Kopyalama ─────────────────────────────────────────────────────

    public async Task CopyObjectAsync(
        string sourceBucket,
        string sourceKey,
        string destinationBucket,
        string destinationKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceBucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationBucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationKey);

        var sourceArgs = new CopySourceObjectArgs()
            .WithBucket(sourceBucket)
            .WithObject(sourceKey);

        var args = new CopyObjectArgs()
            .WithBucket(destinationBucket)
            .WithObject(destinationKey)
            .WithCopyObjectSource(sourceArgs);

        await _managementClient.CopyObjectAsync(args, cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Nesne kopyalandı. Kaynak: {SourceBucket}/{SourceKey}, Hedef: {DestBucket}/{DestKey}",
            sourceBucket, sourceKey, destinationBucket, destinationKey);
    }

    // ─── Bucket Oluşturma ─────────────────────────────────────────────────────

    public async Task EnsureBucketExistsAsync(
        string bucket,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);

        var existsArgs = new BucketExistsArgs().WithBucket(bucket);
        var exists     = await _managementClient.BucketExistsAsync(existsArgs, cancellationToken).ConfigureAwait(false);

        if (exists)
        {
            logger.LogDebug("Bucket zaten mevcut: {Bucket}", bucket);
            return;
        }

        var makeArgs = new MakeBucketArgs().WithBucket(bucket);
        await _managementClient.MakeBucketAsync(makeArgs, cancellationToken).ConfigureAwait(false);

        logger.LogInformation("Bucket oluşturuldu: {Bucket}", bucket);
    }

    // ─── Object Key Üretici ───────────────────────────────────────────────────

    /// <summary>
    /// Format: <c>{entityType}/{entityId}/{uuidv7}{.ext}</c>
    /// Örnek: <c>profiles/usr-01jx.../01jx....jpg</c>
    /// </summary>
    public string GenerateObjectKey(string entityType, string entityId, string fileExtension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

        var ext = fileExtension.StartsWith('.') ? fileExtension : $".{fileExtension}";
        return $"{entityType.ToLowerInvariant()}/{entityId}/{Guid.CreateVersion7()}{ext.ToLowerInvariant()}";
    }

    // ─── Download Cache Temizleme ─────────────────────────────────────────────

    private async Task InvalidateDownloadCacheAsync(
        string bucket,
        string objectKey,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"{DownloadCachePrefix}{bucket}:{objectKey}";
        await cache.RemoveAsync(cacheKey, cancellationToken).ConfigureAwait(false);
    }

    // ─── Client Builder'lar ───────────────────────────────────────────────────

    private static IMinioClient BuildManagementClient(StorageSettings settings)
    {
        var builder = new MinioClient()
            .WithEndpoint(settings.Endpoint)
            .WithCredentials(settings.AccessKey, settings.SecretKey);

        if (settings.UseSSL)
            builder = builder.WithSSL();

        return builder.Build();
    }

    private static IMinioClient BuildPresignedClient(StorageSettings settings)
    {
        // CDN URL'i parse ederek host ve port'u ayır
        var cdnUri = new Uri(settings.CdnBaseUrl);
        var port   = cdnUri.IsDefaultPort ? -1 : cdnUri.Port;
        var useSsl = cdnUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase);

        var builder = port > 0
            ? new MinioClient().WithEndpoint(cdnUri.Host, port)
            : new MinioClient().WithEndpoint(cdnUri.Host);

        builder = builder.WithCredentials(settings.AccessKey, settings.SecretKey);

        if (useSsl)
            builder = builder.WithSSL();

        return builder.Build();
    }
}
