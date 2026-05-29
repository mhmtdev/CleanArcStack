using CleanArcStack.Application.Common.Models;

namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>
/// Elasticsearch search service abstraction.
/// </summary>
public interface ISearchService
{
    /// <summary>Indexes a document into the specified index.</summary>
    Task<Result> IndexAsync<T>(string indexName, T document, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>Searches documents in the specified index using a query string.</summary>
    Task<Result<IReadOnlyList<T>>> SearchAsync<T>(string indexName, string query, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>Deletes a document from the specified index by id.</summary>
    Task<Result> DeleteAsync(string indexName, string id, CancellationToken cancellationToken = default);
}

