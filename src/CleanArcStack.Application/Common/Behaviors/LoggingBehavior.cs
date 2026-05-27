using Mediator;
using Microsoft.Extensions.Logging;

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

        logger.LogInformation("İşlem başladı: {RequestName} {@Request}", requestName, message);

        var response = await next(message, ct);

        logger.LogInformation("İşlem tamamlandı: {RequestName}", requestName);

        return response;
    }
}

