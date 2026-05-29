using Mediator;
using Microsoft.Extensions.Logging;
using CleanArcStack.Application.Common.Exceptions;

namespace CleanArcStack.Application.Common.Behaviors;

public sealed class LoggingBehavior<TRequest, TResponse>(
    ILogger<LoggingBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
{
    public async ValueTask<TResponse> Handle(
        TRequest message,
        CancellationToken ct,
        MessageHandlerDelegate<TRequest, TResponse> next)
    {
        var requestName = typeof(TRequest).Name;
        logger.LogInformation("Handling {RequestName}", requestName);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var response = await next(message, ct);
            stopwatch.Stop();
            logger.LogInformation(
                "Handled {RequestName} in {ElapsedMilliseconds}ms",
                requestName,
                stopwatch.ElapsedMilliseconds);
            return response;
        }
        catch (Exception ex) when (IsExpectedException(ex))
        {
            // Expected / domain failures — already logged at Warning by GlobalExceptionHandler.
            // Just measure and rethrow; no false Error log here.
            stopwatch.Stop();
            logger.LogDebug(
                "{RequestName} completed with expected failure in {ElapsedMilliseconds}ms: {ExceptionType}",
                requestName,
                stopwatch.ElapsedMilliseconds,
                ex.GetType().Name);
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            logger.LogError(ex,
                "Request {RequestName} failed unexpectedly after {ElapsedMilliseconds}ms",
                requestName,
                stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
    
    private static bool IsExpectedException(Exception ex) =>
        ex is ValidationException
            or NotFoundException
            or ConflictException
            or AppException
            or UnauthorizedAccessException
            or OperationCanceledException;
}

