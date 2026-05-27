using System.Diagnostics;
using Mediator;
using Microsoft.Extensions.Logging;

namespace CleanArcStack.Application.Common.Behaviors;

public sealed class PerformanceBehavior<TRequest, TResponse>(
    ILogger<PerformanceBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
{
    private const int SlowRequestThresholdMs = 500;

    public async ValueTask<TResponse> Handle(
        TRequest message,
        CancellationToken ct,
        MessageHandlerDelegate<TRequest, TResponse> next)
    {
        var sw = Stopwatch.StartNew();
        var response = await next(message, ct);
        sw.Stop();

        if (sw.ElapsedMilliseconds > SlowRequestThresholdMs)
            logger.LogWarning(
                "Yavaş istek tespit edildi: {RequestName} ({Elapsed}ms) {@Request}",
                typeof(TRequest).Name, sw.ElapsedMilliseconds, message);

        return response;
    }
}

