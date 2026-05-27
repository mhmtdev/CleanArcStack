namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>Nesne depolama servisi arayüzü (MinIO/S3).</summary>
public interface IStorageService
{
    Task<string> UploadAsync(string bucket, string objectKey, Stream content, string contentType, CancellationToken ct = default);
    Task<string> GetPresignedDownloadUrlAsync(string bucket, string objectKey, TimeSpan expiry, CancellationToken ct = default);
    Task<string> GetPresignedUploadUrlAsync(string bucket, string objectKey, TimeSpan expiry, CancellationToken ct = default);
    Task DeleteAsync(string bucket, string objectKey, CancellationToken ct = default);
    Task<bool> ObjectExistsAsync(string bucket, string objectKey, CancellationToken ct = default);
    Task EnsureBucketExistsAsync(string bucket, CancellationToken ct = default);
}

