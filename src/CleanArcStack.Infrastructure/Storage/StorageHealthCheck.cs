using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Settings;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CleanArcStack.Infrastructure.Storage;

internal sealed class StorageHealthCheck(
    IStorageService storage,
    IOptions<StorageSettings> options) : IHealthCheck
{
    private readonly StorageSettings _settings = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Public ve private bucket'ların erişilebilirliğini kontrol et
            await storage.EnsureBucketExistsAsync(_settings.PublicBucket, cancellationToken).ConfigureAwait(false);
            await storage.EnsureBucketExistsAsync(_settings.PrivateBucket, cancellationToken).ConfigureAwait(false);

            return HealthCheckResult.Healthy(
                $"MinIO erişilebilir. Bucket'lar: [{_settings.PublicBucket}, {_settings.PrivateBucket}]");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(
                description: "MinIO erişilemiyor.",
                exception: ex,
                data: new Dictionary<string, object>
                {
                    ["endpoint"] = _settings.Endpoint,
                    ["cdnBaseUrl"] = _settings.CdnBaseUrl
                });
        }
    }
}

