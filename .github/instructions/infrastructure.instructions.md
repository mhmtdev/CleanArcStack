---
applyTo: "src/Infrastructure/**,src/CleanArcStack.Infrastructure/**,src/Application/**/Interfaces/IStorageService.cs,src/CleanArcStack.Application/**/Interfaces/IStorageService.cs,src/Application/**/Events/**,src/CleanArcStack.Application/**/EventHandlers/**,nginx/**,**/nginx.conf"
---

# Infrastructure Layer

This file is the canonical source for Infrastructure layer coding rules and MinIO service usage patterns.

- **Nginx setup & configuration** → `nginx.instructions.md`
- **MinIO setup, docker-compose, bucket constants, settings** → `minio.instructions.md`

Implements all Application/Domain interfaces. Never expose infrastructure types upward.

> Cross-cutting style rules (sealed, primary constructors, ConfigureAwait, TimeProvider, etc.) are defined in
> `copilot-instructions.md` and apply here without repetition. This file covers Infrastructure-specific patterns only.

---

## Core Rules

- All Infrastructure DI registrations live in `DependencyInjection.cs` as private static extension methods.
- `IConfiguration` **may** be accepted in `DependencyInjection.cs` static extension methods — that is the only acceptable place. Never inject `IConfiguration` into service classes; use `IOptions<TSettings>` there.
- Strongly typed IDs require EF Core `HasConversion(...)` in their `IEntityTypeConfiguration<T>`.
- Read paths use `AsNoTracking()` — no exceptions.
- MassTransit Outbox is mandatory — never publish integration events directly from command handlers.
- Always run `MigrateAsync()` in real environments; never `EnsureCreated()`.
- Migration naming: `{YYYYMMDD}_{PascalCaseDescription}`.
- **No generic `IRepository<TEntity>`** — use entity-specific repository interfaces (see Domain instructions).
- Repository implementations are `internal sealed` — never exposed outside Infrastructure.
- `AppDbContext` must **not** be injected into Application handlers or service constructors outside of Infrastructure.

---

## Repository Implementation Pattern

Each repository is `internal sealed`, lives in `Persistence/Repositories/`, and implements the matching Domain interface.
`ConfigureAwait(false)` is mandatory on every async call.

```csharp
internal sealed class OrderRepository(AppDbContext dbContext) : IOrderRepository
{
    public async Task<Order?> GetByIdAsync(OrderId id, CancellationToken ct = default)
        => await dbContext.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            .ConfigureAwait(false);

    public async Task<bool> ExistsAsync(OrderId id, CancellationToken ct = default)
        => await dbContext.Orders
            .AsNoTracking()
            .AnyAsync(o => o.Id == id, ct)
            .ConfigureAwait(false);

    public void Add(Order order) => dbContext.Orders.Add(order);
    public void Update(Order order) => dbContext.Orders.Update(order);
    public void Remove(Order order) => dbContext.Orders.Remove(order);
}
```

Identity entities (`AppUser`) are special — their repository wraps both `UserManager<AppUser>` and
`AppDbContext`. The `AddRefreshToken` method inserts directly into the `RefreshToken` DbSet (bypassing
the navigation property) to avoid ConcurrencyStamp conflicts caused by Identity's own `SaveChangesAsync`.

```csharp
internal sealed class UserRepository(
    AppDbContext dbContext,
    UserManager<AppUser> userManager) : IUserRepository
{
    public async Task<AppUser?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, ct)
            .ConfigureAwait(false);

    public async Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default)
        => await userManager.FindByEmailAsync(email).ConfigureAwait(false);

    public async Task<AppUser?> GetByRefreshTokenAsync(string token, CancellationToken ct = default)
        => await dbContext.Users
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.RefreshTokens.Any(rt => rt.Token == token), ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> GetRolesAsync(AppUser user, CancellationToken ct = default)
    {
        var roles = await userManager.GetRolesAsync(user).ConfigureAwait(false);
        return [.. roles];
    }

    public void AddRefreshToken(RefreshToken token) => dbContext.Set<RefreshToken>().Add(token);
    public void Update(AppUser user) => dbContext.Users.Update(user);
}
```

### Repository DI Registration

Repositories are registered inside `AddPersistence` alongside `IUnitOfWork`:

```csharp
private static IServiceCollection AddPersistence(
    this IServiceCollection services, IConfiguration configuration)
{
    // ... DbContext registration ...

    services.AddScoped<IUnitOfWork, UnitOfWork>();
    services.AddScoped<IUserRepository, UserRepository>();
    services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
    // add new repositories here as features grow

    return services;
}
```

---

## UnitOfWork — Domain Event Dispatch

`UnitOfWork` collects domain events from all tracked `AggregateRoot` entities, clears them **before**
saving (prevents re-dispatch on EF Core retry), saves changes, then publishes the events via `IPublisher`.

```csharp
public sealed class UnitOfWork(AppDbContext dbContext, IPublisher publisher) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Gather and clear before save — avoids double-dispatch on retry
        var aggregates = dbContext.ChangeTracker
            .Entries<AggregateRoot>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var domainEvents = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());

        var result = await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);

        // Dispatch after successful commit
        foreach (var domainEvent in domainEvents)
            await publisher.Publish(domainEvent, ct).ConfigureAwait(false);

        return result;
    }
}
```

Rules:
- All Infrastructure services must call `IUnitOfWork.SaveChangesAsync` — **never** `dbContext.SaveChangesAsync` directly.
- `AppDbContext` exception: `Seeders` may use `AppDbContext` directly since they run outside the DI-managed `IUnitOfWork` scope (startup utility, no domain events expected).
- `IPublisher` is from `Mediator.Abstractions` — already a dependency of Infrastructure.

---

## DI Registration Pattern

`AddInfrastructure` composes private sub-registrations:

```csharp
public static IServiceCollection AddInfrastructure(
    this IServiceCollection services, IConfiguration configuration)
{
    services
        .AddPersistence(configuration)
        .AddIdentityServices()
        .AddAuthServices(configuration)
        .AddMessaging(configuration)
        .AddCaching(configuration)      // IConnectionMultiplexer registered here
        .AddSearch(configuration)
        .AddStorage(configuration)      // MinIO
        .AddObservability(configuration) // OpenTelemetry — must come after AddCaching
        .AddResilience()
        .AddHealthMonitoring(configuration);
    return services;
}
```

> `AddObservability` must be called **after** `AddCaching` because `AddRedisInstrumentation()`
> (registered inside `WithTracing`) resolves `IConnectionMultiplexer` which is registered by `AddCaching`.

`AddStorage` must:
- Bind `StorageSettings` from the `"MinIO"` config section via `services.Configure<StorageSettings>(...)`
- Register `TimeProvider.System` as singleton (if not already registered)
- Register `MinioStorageService` as `IStorageService` (scoped)

```csharp
private static IServiceCollection AddStorage(
    this IServiceCollection services, IConfiguration configuration)
{
    services.Configure<StorageSettings>(configuration.GetSection("MinIO"));
    services.AddSingleton(TimeProvider.System);
    services.AddScoped<IStorageService, MinioStorageService>();
    return services;
}
```

---

## EF Core — Entity Configuration

Always use `IEntityTypeConfiguration<T>` — never data annotations on domain entities.
Register all configurations in one call inside `OnModelCreating`:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    // MassTransit Outbox tables
    modelBuilder.AddInboxStateEntity();
    modelBuilder.AddOutboxMessageEntity();
    modelBuilder.AddOutboxStateEntity();
}
```

Configuration example:

```csharp
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Id)
            .HasConversion(id => id.Value, value => new OrderId(value))
            .ValueGeneratedNever();

        builder.Property(o => o.Status)
            .HasConversion<string>()
            .HasMaxLength(50);

        builder.OwnsOne(o => o.TotalAmount, money =>
        {
            money.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            money.Property(x => x.Currency).HasMaxLength(3);
        });

        builder.HasIndex(o => o.CustomerId);
        builder.HasIndex(o => new { o.CustomerId, o.Status });
        builder.HasIndex(o => o.CreatedAt).IsDescending();
        builder.HasIndex(o => new { o.Status, o.CreatedAt })
            .IncludeProperties(o => new { o.Id, o.CustomerId });
    }
}
```

---

## EF Core — Performance Query Rules

**AsNoTracking on all read queries — no exceptions.**

Prefer:
- DTO projections with `Select(...)`
- Compiled queries on hot paths (`EF.CompileAsyncQuery`)
- `ExecuteUpdateAsync` / `ExecuteDeleteAsync` for bulk mutations
- Keyset pagination on large tables
- Streaming (`AsAsyncEnumerable`) for exports
- `SqlQuery<T>` for non-entity reporting projections

Never:
- `Include()` in Application query handlers
- `ToList()` mid-chain
- `CountAsync() > 0` for existence checks — use `AnyAsync`
- N+1 loops over related data
- Offset pagination on very large tables when keyset is feasible

---

## Caching — ICacheService

Current implementation uses `RedisCacheService` backed by `StackExchange.Redis`.
`HybridCache` (`Microsoft.Extensions.Caching.Hybrid`) is the recommended upgrade path when multi-tier L1+L2 caching is needed.

`ICacheService` contract (Application layer):

```csharp
public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task<bool> ExistsAsync(string key, CancellationToken ct = default);
}
```

Rules:
- Use Redis-specific primitives (`IConnectionMultiplexer`) only when `ICacheService` cannot cover the use case (distributed locks, pub/sub).
- Negative-cache invalid API keys for 5 minutes to prevent repeated DB hits.
- Avoid `KEYS` / broad prefix scanning on hot paths.
- `ConfigureAwait(false)` is mandatory on every async Redis call.

---

## Messaging — MassTransit Registration

```csharp
services.AddMassTransit(x =>
{
    x.SetKebabCaseEndpointNameFormatter();

    // Assembly scan: consumers + paired ConsumerDefinition<T> are picked up automatically
    x.AddConsumers(typeof(InfrastructureAssemblyMarker).Assembly);

    x.AddEntityFrameworkOutbox<AppDbContext>(options =>
    {
        options.UsePostgres();
        options.UseBusOutbox();
    });

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(settings.Host, settings.VirtualHost, host =>
        {
            host.Username(settings.Username);
            host.Password(settings.Password);
        });

        cfg.UseMessageRetry(retry => retry.Exponential(
            5,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(2)));

        cfg.ConfigureEndpoints(context);
    });
});
```

### Consumer Pattern

```csharp
public sealed class OrderCreatedIntegrationEventConsumer(
    IMediator mediator,
    ICacheService cache,
    ILogger<OrderCreatedIntegrationEventConsumer> logger
) : IConsumer<OrderCreatedIntegrationEvent>
{
    public async Task Consume(ConsumeContext<OrderCreatedIntegrationEvent> context)
    {
        var msg = context.Message;

        // Idempotency — check EventId via Redis before processing
        var idempotencyKey = $"consumed:{msg.EventId}";
        if (await cache.GetAsync<bool>(idempotencyKey, context.CancellationToken)
                       .ConfigureAwait(false))
        {
            logger.LogWarning("Duplicate event {EventId} skipped", msg.EventId);
            return;
        }

        logger.LogInformation("Consuming {Event} OrderId:{OrderId} CorrelationId:{CorrelationId}",
            nameof(OrderCreatedIntegrationEvent), msg.OrderId, context.CorrelationId);

        var result = await mediator.Send(
            new ProcessOrderCreatedCommand(msg.OrderId, msg.CustomerId),
            context.CancellationToken);

        if (result.IsFailure)
            throw new InvalidOperationException(result.Error.Description); // triggers retry

        await cache.SetAsync(idempotencyKey, true, TimeSpan.FromHours(24),
                             context.CancellationToken).ConfigureAwait(false);
    }
}
```

### Consumer Definition

```csharp
public sealed class OrderCreatedConsumerDefinition
    : ConsumerDefinition<OrderCreatedIntegrationEventConsumer>
{
    public OrderCreatedConsumerDefinition() => ConcurrentMessageLimit = 10;

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpoint,
        IConsumerConfigurator<OrderCreatedIntegrationEventConsumer> consumer,
        IRegistrationContext context)
    {
        endpoint.UseMessageRetry(r =>
            r.Exponential(3, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2)));
        endpoint.UseDelayedRedelivery(r =>
            r.Intervals(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30)));
    }
}
```

### Publisher Implementation

Publisher interfaces are defined in the Application layer. Implementations live here in Infrastructure:

```csharp
internal sealed class OrderEventPublisher(IPublishEndpoint publishEndpoint) : IOrderEventPublisher
{
    public async Task PublishOrderCreatedAsync(OrderCreatedIntegrationEvent @event, CancellationToken ct) =>
        await publishEndpoint.Publish(@event, ct).ConfigureAwait(false);
}
```

### Rules
- `SetKebabCaseEndpointNameFormatter()` must always be called — queue names are kebab-case.
- Register consumers by assembly scan — no manual per-consumer wiring.
- `ConsumerDefinition<T>` is automatically discovered alongside its consumer by `AddConsumers`.
- Integration Events are plain `sealed record` DTOs — no domain logic.
- Always include `EventId` + `OccurredOn` in every integration event.
- Idempotency check via Redis `EventId` cache key at the start of every consumer.
- Consumers dispatch to Application via `IMediator` — no business logic in consumers.
- Throw on failure — lets MassTransit retry policy activate.
- Outbox mandatory — never publish integration events directly from command handlers.
- Dead-letter via delayed redelivery: 5m → 15m → 30m.
- Preserve `CorrelationId` when publishing or consuming messages.
- `ConfigureAwait(false)` is mandatory on all async calls inside consumers and publishers.

---

## Health Checks — Tagging Convention

```csharp
services.AddHealthChecks()
    // Liveness — is the process alive?
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])

    // Readiness — are all external dependencies available?
    .AddNpgSql(connectionString, name: "postgres", tags: ["ready", "db"])
    .AddRedis(redisConnection,   name: "redis",    tags: ["ready", "cache"])
    .AddCheck("rabbitmq", ...,                     tags: ["ready", "messaging"])
    .AddCheck<ElasticsearchHealthCheck>("elasticsearch", tags: ["ready", "search"])
    .AddCheck<StorageHealthCheck>("minio",          tags: ["ready", "storage"]);
```

Rules:
- `"live"` tag → liveness probe (`/health/live`) — process health only.
- `"ready"` tag → readiness probe (`/health/ready`) — all external dependencies.
- `StorageHealthCheck` also verifies that required buckets exist.
- Every external dependency must have a health check registered in `AddHealthMonitoring`.

---

## Object Storage — MinIO Service Usage

> For setup, docker-compose configuration, bucket constants, and settings see `minio.instructions.md`.

### Dual-Client Pattern

`MinioStorageService` keeps two separate `IMinioClient` instances:

| Client | Endpoint | Usage |
|---|---|---|
| `_managementClient` | `StorageSettings.Endpoint` (`minio:9000`) | Upload, delete, stat, bucket management |
| `_presignedClient` | `StorageSettings.CdnBaseUrl` (`http://localhost:9080`) | Presigned URL generation for client-facing URLs |

Why two clients:
- Management operations must use the internal Docker network endpoint.
- Presigned URLs must embed the public CDN hostname that clients can actually reach.

```csharp
await _managementClient.PutObjectAsync(args, ct).ConfigureAwait(false);
var url = await _presignedClient.PresignedGetObjectAsync(args).ConfigureAwait(false);
```

### Download URL Cache

Presigned download URLs for private buckets are cached with a `TTL - 60s` margin:

```csharp
var cacheKey = $"storage:download:{bucket}:{objectKey}";
var cached = await cache.GetAsync<PresignedUrlResult>(cacheKey, ct).ConfigureAwait(false);

if (cached is not null && cached.ExpiresAt > timeProvider.GetUtcNow().AddSeconds(60))
    return cached;
```

Rules:
- Invalidate cached download URL entries after upload, replacement, or deletion.
- Cache only reusable URL metadata; do not cache upload streams.

### Upload Flow

1. **Preferred:** Generate a presigned upload URL; client uploads directly to MinIO.
2. **Alternative:** Server-side stream upload for small or transformed files.

After issuing a presigned upload URL, verify completion with `ObjectExistsAsync` before finalising DB state.

```
1. Client  → POST /upload-url      → Backend
2. Backend → PresignedPutObjectAsync → presigned URL
3. Client  → PUT presigned URL     → MinIO (direct)
4. Client  → POST /confirm         → Backend
5. Backend → ObjectExistsAsync     → MinIO
6. Backend → SaveChangesAsync      → DB
```

### General Rules

- Never reference the MinIO SDK (`Minio.*`) from Application code — use `IStorageService` only.
- `ConfigureAwait(false)` is mandatory on all async MinIO calls.
- MinIO presigned URLs must always be generated via `_presignedClient` (CDN hostname), never via `_managementClient`.
- `MinioStorageService` must be registered as `internal sealed` — never expose it outside Infrastructure.

---

## Infrastructure Summary Rules

- No scattered service registrations outside `DependencyInjection.cs`.
- No frontend hosting rules in Nginx or Docker while the product remains backend-only.
- Nginx `:80` proxies API only; `:9080` fronts MinIO only.
- Forwarded headers must be processed in ASP.NET Core when running behind Nginx.

---

## OpenTelemetry — Observability

### TelemetrySettings

Bind from the `"Telemetry"` config section. Sensitive values (`ApmSecretToken`) come from
`.secrets/Telemetry__ApmSecretToken` via Docker secrets + `AddKeyPerFile`.

```json
// appsettings.json — non-sensitive defaults only
"Telemetry": {
  "ServiceName": "CleanArcStack.API",
  "ServiceVersion": "1.0.0",
  "ApmServerUrl": ""   // overridden by Telemetry__ApmServerUrl env var in Docker
}
```

`TelemetrySettings.Enabled` returns `true` only when `ApmServerUrl` is non-empty.
When disabled the entire `AddObservability` registration is skipped — zero overhead in local dev.

### AddObservability Pattern

```csharp
private static IServiceCollection AddObservability(
    this IServiceCollection services, IConfiguration configuration)
{
    var settings = configuration.GetSection("Telemetry").Get<TelemetrySettings>()
                   ?? new TelemetrySettings();

    if (!settings.Enabled)
        return services;

    services.Configure<TelemetrySettings>(configuration.GetSection("Telemetry"));

    services
        .AddOpenTelemetry()
        .ConfigureResource(r => r.AddService(settings.ServiceName, settings.ServiceVersion))
        .WithTracing(tracing => tracing
            .AddAspNetCoreInstrumentation(opt =>
            {
                opt.RecordException = true;
                opt.Filter = ctx =>
                    !ctx.Request.Path.StartsWithSegments("/health") &&
                    !ctx.Request.Path.StartsWithSegments("/metrics");
            })
            .AddHttpClientInstrumentation(opt => opt.RecordException = true)
            .AddEntityFrameworkCoreInstrumentation()
            .AddSource("MassTransit")
            .AddRedisInstrumentation()  // see Redis rule below
            .AddOtlpExporter(otlp =>
            {
                // SDK uses the URL as-is — /v1/traces must be appended explicitly
                otlp.Endpoint = new Uri($"{settings.ApmServerUrl!.TrimEnd('/')}/v1/traces");
                otlp.Protocol = OtlpExportProtocol.HttpProtobuf;

                if (!string.IsNullOrWhiteSpace(settings.ApmSecretToken))
                    otlp.Headers = $"Authorization=Bearer {settings.ApmSecretToken}";
            }));

    return services;
}
```

### Rules

**Redis instrumentation placement:**
- Call `AddRedisInstrumentation()` (no-args overload) **inside `WithTracing()`** — not in a
  `ConfigureOpenTelemetryTracerProvider` callback.
- The no-args overload resolves `IConnectionMultiplexer` from DI automatically.
- When called inside `WithTracing()`, it runs during service registration (before `ServiceProvider`
  is built) — safe to call `ConfigureServices` internally.
- When called inside a `ConfigureOpenTelemetryTracerProvider(sp, builder)` callback, the
  `ServiceProvider` is already built and the SDK throws:
  `NotSupportedException: Services cannot be configured after ServiceProvider has been created.`

```csharp
// ✅ Correct — inside WithTracing(), registration time
.WithTracing(tracing => tracing
    ...
    .AddRedisInstrumentation()
    ...);

// ❌ Wrong — callback runs after ServiceProvider is built
services.ConfigureOpenTelemetryTracerProvider((sp, builder) =>
    builder.AddRedisInstrumentation(sp.GetRequiredService<IConnectionMultiplexer>()));
```

**OTLP endpoint:**
- The OTel .NET SDK does **not** append `/v1/traces` automatically; always build the full URL:
  `new Uri($"{baseUrl.TrimEnd('/')}/v1/traces")`
- Pointing to the bare host (e.g. `http://apm-server:8200`) hits the health/info endpoint (`/`),
  returning `200 OK` but silently discarding all trace data.

**Log–trace correlation:**
- Add `.Enrich.WithSpan()` in Serilog configuration (via `Serilog.Enrichers.Span`) to attach
  `TraceId` and `SpanId` from the active OTel `Activity` to every log entry.
- This enables jumping from a log line in Kibana directly to the matching APM trace.

---
