using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;

namespace CleanArcStack.Infrastructure.Storage;

internal sealed class MinioStorageService(
    IOptions<StorageSettings> options,
    ICacheService cache,
    TimeProvider timeProvider,
    ILogger<MinioStorageService> logger
) : IStorageService
{
    private readonly StorageSettings _settings = options.Value;

    // Management client — iç ağ endpoint (minio:9000)
    private IMinioClient ManagementClient => new MinioClient()
        .WithEndpoint(_settings.Endpoint)
        .WithCredentials(_settings.AccessKey, _settings.SecretKey)
        .WithSSL(_settings.UseSSL)
        .Build();

    // Presigned client — CDN hostname (localhost:9080)
    private IMinioClient PresignedClient
    {
        get
        {
            var uri = new Uri(_settings.CdnBaseUrl);
            return new MinioClient()
                .WithEndpoint(uri.Host, uri.Port)
                .WithCredentials(_settings.AccessKey, _settings.SecretKey)
                .WithSSL(uri.Scheme == "https")
                .Build();
        }
    }

    public async Task<string> UploadAsync(
        string bucket, string objectKey, Stream content, string contentType,
        CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(bucket, ct).ConfigureAwait(false);

        var args = new PutObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(content.Length)
            .WithContentType(contentType);

        await ManagementClient.PutObjectAsync(args, ct).ConfigureAwait(false);

        // Yükleme sonrası önbelleği geçersiz kıl
        await cache.RemoveAsync($"storage:download:{bucket}:{objectKey}", ct).ConfigureAwait(false);

        logger.LogInformation("Object uploaded Bucket:{Bucket} Key:{ObjectKey}", bucket, objectKey);

        return objectKey;
    }

    public async Task<string> GetPresignedDownloadUrlAsync(
        string bucket, string objectKey, TimeSpan expiry,
        CancellationToken ct = default)
    {
        var cacheKey = $"storage:download:{bucket}:{objectKey}";
        var cached = await cache.GetAsync<string>(cacheKey, ct).ConfigureAwait(false);
        if (cached is not null)
            return cached;

        var args = new PresignedGetObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithExpiry((int)expiry.TotalSeconds);

        var url = await PresignedClient.PresignedGetObjectAsync(args).ConfigureAwait(false);

        // URL'yi TTL - 60sn önbelleğe al
        var cacheTtl = expiry - TimeSpan.FromSeconds(60);
        if (cacheTtl > TimeSpan.Zero)
            await cache.SetAsync(cacheKey, url, cacheTtl, ct).ConfigureAwait(false);

        return url;
    }

    public async Task<string> GetPresignedUploadUrlAsync(
        string bucket, string objectKey, TimeSpan expiry,
        CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(bucket, ct).ConfigureAwait(false);

        var args = new PresignedPutObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey)
            .WithExpiry((int)expiry.TotalSeconds);

        return await PresignedClient.PresignedPutObjectAsync(args).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string bucket, string objectKey, CancellationToken ct = default)
    {
        var args = new RemoveObjectArgs()
            .WithBucket(bucket)
            .WithObject(objectKey);

        await ManagementClient.RemoveObjectAsync(args, ct).ConfigureAwait(false);

        // Silme sonrası önbelleği geçersiz kıl
        await cache.RemoveAsync($"storage:download:{bucket}:{objectKey}", ct).ConfigureAwait(false);

        logger.LogInformation("Object deleted Bucket:{Bucket} Key:{ObjectKey}", bucket, objectKey);
    }

    public async Task<bool> ObjectExistsAsync(string bucket, string objectKey, CancellationToken ct = default)
    {
        try
        {
            var args = new StatObjectArgs()
                .WithBucket(bucket)
                .WithObject(objectKey);

            await ManagementClient.StatObjectAsync(args, ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task EnsureBucketExistsAsync(string bucket, CancellationToken ct = default)
    {
        var existsArgs = new BucketExistsArgs().WithBucket(bucket);
        var exists = await ManagementClient.BucketExistsAsync(existsArgs, ct).ConfigureAwait(false);

        if (!exists)
        {
            var makeArgs = new MakeBucketArgs().WithBucket(bucket);
            await ManagementClient.MakeBucketAsync(makeArgs, ct).ConfigureAwait(false);
            logger.LogInformation("Bucket created Bucket:{Bucket}", bucket);
        }
    }
}

