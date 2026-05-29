using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.API.Common;
using CleanArcStack.Infrastructure.Identity;

namespace CleanArcStack.API.Middleware;

/// <summary>
/// Enforces API key authentication on every incoming request.
/// The key must be provided via the <c>X-Api-Key</c> header.
/// This runs before ASP.NET Core authentication/authorization so it cannot
/// be bypassed with <c>[AllowAnonymous]</c>.
/// Health check paths are always public; dev tool paths are bypassed in Development only.
/// </summary>
public sealed class ApiKeyMiddleware(
    RequestDelegate next,
    IWebHostEnvironment env,
    ILogger<ApiKeyMiddleware> logger)
{
    // Always public — Docker / K8s probes + HealthChecks UI static assets have no API key
    private static readonly string[] HealthPrefixes = ["/health", "/health-ui", "/health-ui-api", "/ui/resources"];

    // Development-only bypasses — Scalar UI, OpenAPI spec, dev tools
    private static readonly string[] DevBypassPrefixes = ["/scalar", "/openapi", "/api/v1/dev"];

    public async Task InvokeAsync(HttpContext context, IApiKeyService apiKeyService)
    {
        // Allow CORS preflight to pass through without an API key
        if (HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        // Health check endpoints are always public
        if (IsHealthPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (env.IsDevelopment() && IsDevBypassPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue(ApiKeyAuthHandler.HeaderName, out var rawKey)
            || string.IsNullOrWhiteSpace(rawKey))
        {
            logger.LogWarning(
                "API key missing. Path: {Path}, IP: {IP}, CorrelationId: {CorrelationId}",
                context.Request.Path,
                context.Connection.RemoteIpAddress,
                GetCorrelationId(context));

            await WriteUnauthorizedAsync(
                context,
                "Auth.MissingApiKey",
                $"'{ApiKeyAuthHandler.HeaderName}' header zorunludur.");
            return;
        }

        var isValid = await apiKeyService.ValidateAsync(rawKey.ToString(), context.RequestAborted);

        if (!isValid)
        {
            logger.LogWarning(
                "Invalid API key attempt. Path: {Path}, IP: {IP}, CorrelationId: {CorrelationId}",
                context.Request.Path,
                context.Connection.RemoteIpAddress,
                GetCorrelationId(context));

            await WriteUnauthorizedAsync(
                context,
                "Auth.InvalidApiKey",
                "Geçersiz veya devre dışı bırakılmış API anahtarı.");
            return;
        }

        await next(context);
    }

    private static Task WriteUnauthorizedAsync(HttpContext context, string code, string message)
    {
        context.Response.StatusCode  = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";

        var body = ApiResponse.Fail(
            new ApiError(code, message),
            context.TraceIdentifier);

        return context.Response.WriteAsJsonAsync(body);
    }

    private static bool IsHealthPath(PathString path) =>
        HealthPrefixes.Any(prefix =>
            path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));

    private static bool IsDevBypassPath(PathString path) =>
        DevBypassPrefixes.Any(prefix =>
            path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));

    private static string GetCorrelationId(HttpContext context) =>
        context.Items.TryGetValue("CorrelationId", out var correlationId)
            ? correlationId?.ToString() ?? context.TraceIdentifier
            : context.TraceIdentifier;
}
