using CleanArcStack.API.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CleanArcStack.API.Middleware;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var traceId = ctx.TraceIdentifier;

        var (status, error) = ex switch
        {
            FluentValidation.ValidationException ve => (422, new ApiError(
                "Validation.Failed",
                "Bir veya daha fazla doğrulama hatası oluştu.",
                ve.Errors.Select(e => new ApiErrorDetail(e.PropertyName, e.ErrorMessage)).ToList())),

            UnauthorizedAccessException => (401, new ApiError(
                "Auth.Unauthorized",
                "Kimlik doğrulama gerekli.")),

            OperationCanceledException => (408, new ApiError(
                "Request.Cancelled",
                "İstek iptal edildi.")),

            _ => (500, new ApiError(
                "Server.Error",
                "Beklenmeyen bir sunucu hatası oluştu."))
        };

        if (status >= 500)
            logger.LogError(ex, "İşlenmeyen istisna [{TraceId}]", traceId);
        else
            logger.LogWarning(ex, "İşlenen istisna [{TraceId}]", traceId);

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(ApiResponse.Fail(error, traceId), ct);
        return true;
    }
}

