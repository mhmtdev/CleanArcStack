---
applyTo: "src/Application/**,src/CleanArcStack.Application/**"
---

# Application Layer

Depends only on Domain. No EF Core, Redis, RabbitMQ, or any infrastructure reference — use interfaces exclusively.

## Package
```xml
<PackageReference Include="Mediator" Version="2.*" />
<!-- Source generator — no reflection, faster than MediatR -->
```

## Key Differences from MediatR
| MediatR | Mediator |
|---|---|
| `using MediatR;` | `using Mediator;` |
| `ISender` | `IMediator` |
| `IRequest<T>` | `IRequest<T>` ✅ same |
| `IRequestHandler<C,R>` | `IRequestHandler<C,R>` ✅ same |
| `INotification` | `INotification` ✅ same |
| `IPipelineBehavior<,>` | `IPipelineBehavior<,>` ✅ same |
| `services.AddMediatR(...)` | `services.AddMediator(...)` |

## Command Pattern
```csharp
using Mediator;

public sealed record CreateOrderCommand(Guid CustomerId, IReadOnlyList<CreateOrderItemDto> Items)
    : IRequest<Result<Guid>>;

public sealed class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Items).NotEmpty().WithMessage("Sipariş en az bir kalem içermelidir.");
    }
}

public sealed class CreateOrderCommandHandler(
    IOrderRepository repository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : IRequestHandler<CreateOrderCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateOrderCommand request, CancellationToken ct)
    {
        var order = Order.Create(new CustomerId(request.CustomerId), timeProvider);
        repository.Add(order);
        await unitOfWork.SaveChangesAsync(ct);
        return order.Id.Value;
    }
}
```

## Query Pattern
```csharp
public sealed record GetOrderByIdQuery(Guid OrderId)
    : IRequest<Result<OrderResponse>>, ICacheQuery
{
    public string CacheKey => $"orders:{OrderId}";
    public TimeSpan Expiration => TimeSpan.FromMinutes(10);
}

public sealed class GetOrderByIdQueryHandler(IOrderRepository repository)
    : IRequestHandler<GetOrderByIdQuery, Result<OrderResponse>>
{
    public async ValueTask<Result<OrderResponse>> Handle(GetOrderByIdQuery request, CancellationToken ct)
    {
        var order = await repository.GetByIdAsync(new OrderId(request.OrderId), ct);
        if (order is null)
            return OrderErrors.NotFound;

        return order.ToResponse();
    }
}
```

## Integration Event Contract

Integration events are plain `sealed record` DTOs defined in the Application layer and consumed by Infrastructure publishers and consumers.

```csharp
// Always include EventId + OccurredOn for idempotency
public sealed record OrderCreatedIntegrationEvent(
    Guid EventId,
    Guid OrderId,
    Guid CustomerId,
    decimal TotalAmount,
    string Currency,
    DateTime OccurredOn
);
```

## Publisher Interface

Publisher interfaces live in the Application layer so handlers never reference MassTransit directly.

```csharp
// src/Application/Features/Orders/Interfaces/IOrderEventPublisher.cs
public interface IOrderEventPublisher
{
    Task PublishOrderCreatedAsync(OrderCreatedIntegrationEvent @event, CancellationToken ct = default);
}
```

## Domain Event Handler

```csharp
public sealed class OrderCreatedDomainEventHandler(
    IOrderEventPublisher publisher,
    TimeProvider timeProvider
) : INotificationHandler<OrderCreatedDomainEvent>
{
    public async ValueTask Handle(OrderCreatedDomainEvent notification, CancellationToken ct)
    {
        var integrationEvent = new OrderCreatedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            OrderId: notification.OrderId,
            CustomerId: notification.CustomerId,
            TotalAmount: notification.TotalAmount,
            Currency: notification.Currency,
            OccurredOn: timeProvider.GetUtcNow().UtcDateTime);

        await publisher.PublishOrderCreatedAsync(integrationEvent, ct);
    }
}
```

## DI Registration
```csharp
services.AddMediator(options =>
{
    options.Namespace = "DaycareTracking.Application";
    options.DefaultServiceLifetime = ServiceLifetime.Scoped;
});
```

## Pipeline Behavior Registration Order
```csharp
services.AddSingleton(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
services.AddSingleton(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
services.AddSingleton(typeof(IPipelineBehavior<,>), typeof(PerformanceBehavior<,>));
services.AddSingleton(typeof(IPipelineBehavior<,>), typeof(CachingBehavior<,>));
```

## Common Interfaces
```csharp
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task RemoveByPrefixAsync(string prefix, CancellationToken ct = default);
}

public interface ICacheQuery
{
    string CacheKey { get; }
    TimeSpan Expiration { get; }
}

public interface ICurrentUser
{
    Guid UserId { get; }
    string Email { get; }
    IReadOnlyList<string> Roles { get; }
    bool IsAuthenticated { get; }
}
```

## Rules
- Every Command/Query **must** have a paired validator — no exceptions.
- Always return `Result<T>` — never throw for expected failures.
- Use `IReadOnlyList<T>` for collection parameters and returns, not `List<T>`.
- Handlers dispatch domain events implicitly via `SaveChangesAsync` — not manually.
- Cache invalidation after mutating commands belongs in the application workflow via `ICacheService`.
- Generic HTTP idempotency is handled in the API layer by `IdempotencyMiddleware`; do not require every command handler to duplicate that same behavior.
- Add handler-level duplicate protection only when a specific business workflow or integration contract requires it.
