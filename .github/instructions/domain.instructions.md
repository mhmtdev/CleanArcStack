---
applyTo: "src/Domain/**"
---

# Domain Layer

Zero external dependencies — no NuGet packages except primitives. Never reference Application, Infrastructure, or API.
Allowed packages: `Mediator.Abstractions` (for `INotification`), `Microsoft.Extensions.Identity.Core` (for Identity primitives).

---

## Aggregate Rules

Every Aggregate:

- Inherits `AggregateRoot`
- Has strongly typed ID
- Controls its own invariants
- Raises Domain Events
- Protects internal collections

Rules:

- Only Aggregate Root can modify child entities.
- External code must never modify child entities directly.
- Aggregate must remain consistent after every method call.
- One transaction modifies one Aggregate instance.
- Aggregates must not reference other aggregates directly (use IDs only).

---

## Entity Rules
- Inherit `BaseEntity` (entities) or `AggregateRoot` (aggregates).
- `private`/`protected` constructors + `static Create(...)` factory methods only.
- No public setters — state changes via explicit domain methods.
- Private `List<T>` collections, exposed as `IReadOnlyList<T>`.
- Strongly typed IDs: `public sealed record OrderId(Guid Value);`
- Validate invariants inside the entity — `throw new DomainException(message)` on violation.
- `TimeProvider` passed into factory methods — never `DateTime.UtcNow` in domain methods.
- Always use `Guid.CreateVersion7()` — never `Guid.NewGuid()`.

```csharp
public sealed class Order : AggregateRoot
{
    private readonly List<OrderItem> _items = [];
    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();
    public OrderStatus Status { get; private set; }

    private Order() { }   // EF Core

    public static Order Create(CustomerId customerId, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(customerId);
        var order = new Order
        {
            Id = Guid.CreateVersion7(),
            CustomerId = customerId,
            Status = OrderStatus.Pending,
            CreatedAt = time.GetUtcNow().UtcDateTime
        };
        order.RaiseDomainEvent(new OrderCreatedDomainEvent(order.Id));
        return order;
    }

    public Result AddItem(ProductId productId, int quantity, Money price)
    {
        if (Status != OrderStatus.Pending)
            return OrderErrors.CannotModifyNonPendingOrder;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        _items.Add(OrderItem.Create(Id, productId, quantity, price));
        return Result.Success();
    }
}
```

---

## BaseEntity

`BaseEntity` holds `Id`, `CreatedAt`, and `UpdatedAt` as auditing primitives.

```csharp
public abstract class BaseEntity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; protected set; }

    protected void SetUpdated() => UpdatedAt = DateTime.UtcNow;
}
```

Rules:
- `BaseEntity` default property values (`CreatedAt`, `Id`) may use `DateTime.UtcNow` and `Guid.CreateVersion7()` as inline defaults — `TimeProvider` cannot be injected at field-initializer level.
- All domain methods that mutate state and touch timestamps must receive `TimeProvider` as a parameter.
- Call `SetUpdated()` inside any method that changes entity state.
- `Id` default is `Guid.CreateVersion7()` — never `Guid.NewGuid()`.

---

## Identity Entities (AppUser)

`AppUser` extends `IdentityUser<Guid>` and cannot inherit `BaseEntity`.

Rules:
- `AppUser` is an exception to the `BaseEntity` inheritance rule — it extends `IdentityUser<Guid>` instead.
- Apply the same conventions manually: private setters, `static Create(...)` factory, `Guid.CreateVersion7()` for `Id`.
- `DateTime.UtcNow` inline defaults are acceptable in Identity entity field initializers (same exception as `BaseEntity`).
- Internal collections (`RefreshTokens`) follow the same private `List<T>` / `IReadOnlyList<T>` pattern.

```csharp
public sealed class AppUser : IdentityUser<Guid>
{
    private readonly List<RefreshToken> _refreshTokens = [];
    public IReadOnlyList<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    public static AppUser Create(string email, string firstName, string lastName) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = email,
        Email = email,
        // ...
    };
}
```

---

## Value Objects
```csharp
public sealed record Money(decimal Amount, string Currency)
{
    public static Money Create(decimal amount, string currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        return new(amount, currency.ToUpperInvariant());
    }
}
```

---

## Domain Events

```csharp
public interface IDomainEvent : INotification
{
    Guid EventId => Guid.NewGuid();
    DateTime OccurredOn => DateTime.UtcNow;
}

public sealed record OrderCreatedDomainEvent(Guid OrderId) : IDomainEvent;
```

Rules:
- Domain events are `sealed record` types.
- Always include `EventId` and `OccurredOn` (supplied by interface defaults).
- Raise via `RaiseDomainEvent(...)` inside the aggregate — never from outside.
- Dispatched implicitly through `SaveChangesAsync` in the Infrastructure layer.

---

## DomainException

`DomainException` takes a `string message` — not an `Error` object.

```csharp
public sealed class DomainException(string message) : Exception(message);
```

Throw it for invariant violations that are not expected to be caught as `Result`:

```csharp
throw new DomainException("Sipariş kalemi miktarı sıfırdan büyük olmalıdır.");
```

For recoverable failures that callers handle, return `Result` instead of throwing.

---

## Error Definitions

Error codes remain in English. Error descriptions (messages) must be written in **Turkish**.

```csharp
public static class OrderErrors
{
    public static readonly Error NotFound =
        new("Order.NotFound", "Sipariş bulunamadı.");
    public static readonly Error CannotModifyNonPendingOrder =
        new("Order.CannotModify", "Yalnızca beklemedeki siparişler değiştirilebilir.");
}
```

---

## Repository Interfaces (Domain)

Interfaces only — no implementation in Domain.

**No generic `IRepository<TEntity>`** — this project uses entity-specific repository interfaces only.
A generic base would leak EF Core concerns and encourage incomplete abstractions.

### Entity-Specific Repositories

Define a dedicated interface for each aggregate root. Add **only** the query methods that the aggregate
actually requires — keep them minimal.

```csharp
public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(OrderId id, CancellationToken ct = default);
    Task<bool> ExistsAsync(OrderId id, CancellationToken ct = default);
    void Add(Order order);
    void Update(Order order);
    void Remove(Order order);
}
```

Identity entities that extend `IdentityUser<Guid>` (e.g. `AppUser`) also get their own repository
interface. Because Identity ships its own management API (`UserManager<T>`), these repositories may
expose role-query helpers alongside standard CRUD:

```csharp
public interface IUserRepository
{
    Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<AppUser?> GetByRefreshTokenAsync(string refreshToken, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetRolesAsync(AppUser user, CancellationToken ct = default);
    /// <summary>
    /// Adds the token directly to the DbSet to avoid ConcurrencyStamp conflicts
    /// caused by Identity's own SaveChangesAsync calls.
    /// </summary>
    void AddRefreshToken(RefreshToken token);
    void Update(AppUser user);
}

public interface IApiKeyRepository
{
    Task<ApiKey?> GetByKeyHashAsync(string keyHash, CancellationToken ct = default);
    Task<bool> ExistsByClientTypeAsync(string clientType, CancellationToken ct = default);
    Task<IReadOnlyList<ApiKey>> GetByClientTypesAsync(
        IReadOnlyList<string> clientTypes, CancellationToken ct = default);
    void Add(ApiKey apiKey);
    void Remove(ApiKey apiKey);
    void RemoveRange(IEnumerable<ApiKey> apiKeys);
}
```

Rules:
- `void Add/Update/Remove` (not async) — changes are flushed by `IUnitOfWork.SaveChangesAsync`.
- Return `IReadOnlyList<T>` from collection queries — never `List<T>`.
- Keep query methods minimal; rich queries belong in Infrastructure projections.
- Application handlers must **never** inject `UserManager<AppUser>` or `AppDbContext` directly — use `IUserRepository`.

---

## Role Constants

Use a `static class` with `const string` fields — never an `enum` for roles.

```csharp
public static class UserRole
{
    public const string Admin  = "Admin";
    public const string Staff  = "Staff";
    public const string Parent = "Parent";
}
```

Rationale: ASP.NET Core Identity and JWT claims compare roles as strings; an enum would require constant `.ToString()` conversions.
