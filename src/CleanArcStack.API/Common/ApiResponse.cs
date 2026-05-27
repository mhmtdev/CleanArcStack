using System.Text.Json.Serialization;

namespace CleanArcStack.API.Common;

public sealed class ApiResponse<T>
{
    public bool Success { get; init; }
    public T? Data { get; init; }
    public ApiError? Error { get; init; }
    public required string TraceId { get; init; }
    public PaginationMeta? Pagination { get; init; }

    public static ApiResponse<T> Ok(T data, string traceId) =>
        new() { Success = true, Data = data, TraceId = traceId };

    public static ApiResponse<T> Fail(ApiError error, string traceId) =>
        new() { Success = false, Error = error, TraceId = traceId };
}

public static class ApiResponse
{
    public static ApiResponse<object> Fail(ApiError error, string traceId) =>
        new() { Success = false, Error = error, TraceId = traceId };
}

public sealed record ApiError(
    string Code,
    string Message,
    IReadOnlyList<ApiErrorDetail>? Details = null);

public sealed record ApiErrorDetail(string Field, string Message);

public sealed record PaginationMeta(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasNextPage,
    bool HasPreviousPage)
{
    public static PaginationMeta From(int page, int pageSize, int totalCount)
    {
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PaginationMeta(
            page, pageSize, totalCount, totalPages,
            page < totalPages, page > 1);
    }
}

