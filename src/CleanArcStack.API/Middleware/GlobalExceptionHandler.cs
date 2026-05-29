using CleanArcStack.API.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ValidationException = CleanArcStack.Application.Common.Exceptions.ValidationException;
using CleanArcStack.Application.Common.Exceptions;

namespace CleanArcStack.API.Middleware;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception exception, CancellationToken ct)
    {
        var traceId = ctx.TraceIdentifier;

        var (status, error) = exception switch
        {
            ValidationException ve => (
                StatusCodes.Status422UnprocessableEntity,
                new ApiError(
                    "Validation.Failed",
                    "Bir veya birden fazla doğrulama hatası oluştu.",
                    ve.Errors
                        .Select(e => new ApiErrorDetail(e.PropertyName, e.ErrorMessage))
                        .ToList())),

            NotFoundException ex => (
                StatusCodes.Status404NotFound,
                new ApiError("Resource.NotFound", $"{ex.EntityName} bulunamadı.")),

            ConflictException ex => (
                StatusCodes.Status409Conflict,
                new ApiError("Resource.Conflict", ex.Message)),

            AppException ex => (
                StatusCodes.Status422UnprocessableEntity,
                new ApiError(ex.Error.Code, ex.Error.Description)),

            UnauthorizedAccessException => (
                StatusCodes.Status401Unauthorized,
                new ApiError("Auth.Unauthorized", "Kimlik doğrulaması gerekli.")),

            OperationCanceledException => (
                StatusCodes.Status408RequestTimeout,
                new ApiError("Request.Cancelled", "İstek iptal edildi.")),

            _ => (
                StatusCodes.Status500InternalServerError,
                new ApiError("Server.Error", "Beklenmeyen bir hata oluştu."))
        };

        if (status >= 500)
            logger.LogError(exception, "İşlenmeyen istisna [{TraceId}]", traceId);
        else
            logger.LogWarning(exception, "İşlenen istisna [{TraceId}]", traceId);

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(ApiResponse.Fail(error, traceId), ct);
        return true;
    }
}

