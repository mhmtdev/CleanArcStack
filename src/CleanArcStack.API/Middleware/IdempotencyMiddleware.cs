using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Infrastructure.Identity;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace CleanArcStack.API.Middleware;

public sealed class IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
{
    private const string IdempotencyHeaderName = "Idempotency-Key";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    private static readonly string[] CachedResponseHeaders = [HeaderNames.Location, HeaderNames.SetCookie];

    public async Task InvokeAsync(HttpContext context, ICacheService cacheService)
    {
        if (!HttpMethods.IsPost(context.Request.Method)
            || !context.Request.Headers.TryGetValue(IdempotencyHeaderName, out var idempotencyKey)
            || string.IsNullOrWhiteSpace(idempotencyKey))
        {
            await next(context);
            return;
        }

        var cacheKey = CreateCacheKey(context, idempotencyKey.ToString());
        var cachedResponse = await cacheService.GetAsync<CachedHttpResponse>(cacheKey, context.RequestAborted);

        if (cachedResponse is not null)
        {
            logger.LogInformation(
                "Idempotent response cache hit for {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            await WriteCachedResponseAsync(context, cachedResponse);
            return;
        }

        var originalResponseBody = context.Response.Body;
        await using var bufferedResponseBody = new MemoryStream();
        context.Response.Body = bufferedResponseBody;

        try
        {
            await next(context);

            bufferedResponseBody.Position = 0;
            using var reader = new StreamReader(bufferedResponseBody, Encoding.UTF8, leaveOpen: true);
            var responseBody = await reader.ReadToEndAsync();
            bufferedResponseBody.Position = 0;

            if (IsCacheableStatusCode(context.Response.StatusCode))
            {
                var responseToCache = new CachedHttpResponse(
                    context.Response.StatusCode,
                    context.Response.ContentType,
                    CaptureHeaders(context.Response.Headers),
                    responseBody);

                await cacheService.SetAsync(cacheKey, responseToCache, CacheDuration, context.RequestAborted);
            }

            await bufferedResponseBody.CopyToAsync(originalResponseBody, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = originalResponseBody;
        }
    }

    private static bool IsCacheableStatusCode(int statusCode) => statusCode is >= 200 and < 300;

    private static async Task WriteCachedResponseAsync(HttpContext context, CachedHttpResponse cachedResponse)
    {
        context.Response.StatusCode = cachedResponse.StatusCode;

        if (!string.IsNullOrWhiteSpace(cachedResponse.ContentType))
            context.Response.ContentType = cachedResponse.ContentType;

        foreach (var header in cachedResponse.Headers)
            context.Response.Headers[header.Key] = new StringValues(header.Value);

        if (!string.IsNullOrEmpty(cachedResponse.Body))
            await context.Response.WriteAsync(cachedResponse.Body, context.RequestAborted);
    }

    private static IReadOnlyDictionary<string, string[]> CaptureHeaders(IHeaderDictionary headers)
    {
        var cachedHeaders = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var headerName in CachedResponseHeaders)
        {
            if (headers.TryGetValue(headerName, out var headerValues))
                cachedHeaders[headerName] = headerValues.Select(static value => value ?? string.Empty).ToArray();
        }

        return cachedHeaders;
    }

    private static string CreateCacheKey(HttpContext context, string idempotencyKey)
    {
        var scope = ResolveRequestScope(context);
        var requestPath = context.Request.Path.ToString();
        var queryString = context.Request.QueryString.HasValue ? context.Request.QueryString.Value : string.Empty;

        return $"idempotency:{context.Request.Method}:{requestPath}{queryString}:{scope}:{ComputeHash(idempotencyKey)}";
    }

    private static string ResolveRequestScope(HttpContext context)
    {
        var subject = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                      ?? context.User.FindFirst("sub")?.Value;

        if (!string.IsNullOrWhiteSpace(subject))
            return $"user:{ComputeHash(subject)}";

        var apiKey = context.Request.Headers[ApiKeyAuthHandler.HeaderName].ToString();
        if (!string.IsNullOrWhiteSpace(apiKey))
            return $"api-key:{ComputeHash(apiKey)}";

        return "anonymous";
    }

    private static string ComputeHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private sealed record CachedHttpResponse(
        int StatusCode,
        string? ContentType,
        IReadOnlyDictionary<string, string[]> Headers,
        string Body);
}


