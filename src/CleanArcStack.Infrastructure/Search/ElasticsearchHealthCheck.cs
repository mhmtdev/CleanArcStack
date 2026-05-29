using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CleanArcStack.Infrastructure.Search;

/// <summary>
/// Elasticsearch cluster health check using plain HttpClient.
/// Avoids version-compatibility header issues between Elastic.Clients.Elasticsearch v9
/// and Elasticsearch server v8 (which only accepts compatible-with=7 or 8).
/// </summary>
internal sealed class ElasticsearchHealthCheck(IHttpClientFactory httpClientFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Named client "elasticsearch-health" is configured in AddHealthMonitoring
            var httpClient = httpClientFactory.CreateClient("elasticsearch-health");
            var response   = await httpClient.GetAsync("/_cluster/health", cancellationToken);

            if (!response.IsSuccessStatusCode)
                return HealthCheckResult.Unhealthy(
                    $"Elasticsearch returned HTTP {(int)response.StatusCode}.");

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            var status = doc.RootElement.GetProperty("status").GetString() ?? "red";

            // yellow = replicas unassigned (expected on single-node setups) → treat as Healthy
            return status switch
            {
                "green" or "yellow" => HealthCheckResult.Healthy($"Elasticsearch cluster status: {status}."),
                _                   => HealthCheckResult.Unhealthy($"Elasticsearch cluster status: {status}.")
            };
        }
        catch (HttpRequestException ex) when (ex.InnerException is System.Net.Sockets.SocketException)
        {
            // Bağlantı reddedildi — yerel geliştirme ortamında Docker servisleri çalışmıyor olabilir.
            return HealthCheckResult.Degraded("Elasticsearch'e bağlanılamıyor (bağlantı reddedildi).", ex);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Elasticsearch'e erişilemiyor.", ex);
        }
    }
}

