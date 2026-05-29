using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using Elastic.Clients.Elasticsearch;
using Microsoft.Extensions.Logging;

// Disambiguate: Elastic.Clients.Elasticsearch also has a 'Result' type
using AppResult = CleanArcStack.Application.Common.Models.Result;

namespace CleanArcStack.Infrastructure.Search;

public sealed class ElasticsearchService(
    ElasticsearchClient client,
    ILogger<ElasticsearchService> logger) : ISearchService
{
    // ── Error catalogue ────────────────────────────────────────────────────
    private static class SearchErrors
    {
        public static Error IndexFailed(string index, string reason) =>
            new("Search.IndexFailed",  $"Failed to index document in '{index}': {reason}");

        public static Error SearchFailed(string index, string reason) =>
            new("Search.SearchFailed", $"Search failed in '{index}': {reason}");

        public static Error DeleteFailed(string index, string reason) =>
            new("Search.DeleteFailed", $"Failed to delete document from '{index}': {reason}");
    }

    // ── Public methods ─────────────────────────────────────────────────────

    public async Task<AppResult> IndexAsync<T>(
        string indexName,
        T document,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        ArgumentNullException.ThrowIfNull(document);

        var response = await client.IndexAsync(document, i => i.Index(indexName), cancellationToken);

        if (!response.IsValidResponse)
        {
            logger.LogWarning(
                "Elasticsearch index failed. Index: {Index}, Error: {Error}",
                indexName, response.DebugInformation);

            return AppResult.Failure(
                SearchErrors.IndexFailed(indexName, response.ElasticsearchServerError?.Error?.Reason ?? "Unknown error"));
        }

        logger.LogDebug("Document indexed. Index: {Index}, Id: {DocId}", indexName, response.Id);
        return AppResult.Success();
    }

    public async Task<Result<IReadOnlyList<T>>> SearchAsync<T>(
        string indexName,
        string query,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var response = await client.SearchAsync<T>(s => s
            .Indices(indexName)
            .Query(q => q.QueryString(qs => qs.Query(query))),
            cancellationToken);

        if (!response.IsValidResponse)
        {
            logger.LogWarning(
                "Elasticsearch search failed. Index: {Index}, Query: {Query}, Error: {Error}",
                indexName, query, response.DebugInformation);

            return AppResult.Failure<IReadOnlyList<T>>(
                SearchErrors.SearchFailed(indexName, response.ElasticsearchServerError?.Error?.Reason ?? "Unknown error"));
        }

        logger.LogDebug(
            "Search completed. Index: {Index}, Hits: {HitCount}",
            indexName, response.Documents.Count);

        return AppResult.Success<IReadOnlyList<T>>(response.Documents.ToList().AsReadOnly());
    }

    public async Task<AppResult> DeleteAsync(
        string indexName,
        string id,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        var response = await client.DeleteAsync(indexName, id, cancellationToken);

        if (!response.IsValidResponse)
        {
            logger.LogWarning(
                "Elasticsearch delete failed. Index: {Index}, Id: {DocId}, Error: {Error}",
                indexName, id, response.DebugInformation);

            return AppResult.Failure(
                SearchErrors.DeleteFailed(indexName, response.ElasticsearchServerError?.Error?.Reason ?? "Unknown error"));
        }

        logger.LogDebug("Document deleted. Index: {Index}, Id: {DocId}", indexName, id);
        return AppResult.Success();
    }
}
