using CleanArcStack.Application.Common.Interfaces;
using Mediator;
using Microsoft.Extensions.Logging;

namespace CleanArcStack.Application.Common.Behaviors;

public sealed class CachingBehavior<TRequest, TResponse>(
    ICacheService cache,
    ILogger<CachingBehavior<TRequest, TResponse>> logger
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
{
    public async ValueTask<TResponse> Handle(
        TRequest message,
        CancellationToken ct,
        MessageHandlerDelegate<TRequest, TResponse> next)
    {
        if (message is not ICacheQuery cacheQuery)
            return await next(message, ct);

        var cached = await cache.GetAsync<TResponse>(cacheQuery.CacheKey, ct);
        if (cached is not null)
        {
            logger.LogDebug("Önbellekten döndürüldü: {CacheKey}", cacheQuery.CacheKey);
            return cached;
        }

        var response = await next(message, ct);

        if (response is not null)
            await cache.SetAsync(cacheQuery.CacheKey, response, cacheQuery.Expiration, ct);

        return response;
    }
}

