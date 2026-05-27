# CLAUDE.md — CleanArcStack (KresTakip)

## Stack
.NET 9 · Clean Architecture · PostgreSQL 16 (EF Core 9) · Redis · RabbitMQ + MassTransit · Elasticsearch 8 · MinIO (S3) · Serilog → ES · OpenTelemetry → Elastic APM · **Martinothamar/Mediator** (NOT MediatR) · FluentValidation · Mapster · Scalar (OpenAPI) · xUnit + FluentAssertions + NSubstitute + Testcontainers

---

## Architecture — Layer Rules (strict one-way)

```
Domain → Application → Infrastructure → API
```

| Layer | Project | What it may NOT reference |
|---|---|---|
| Domain | `CleanArcStack.Domain` | Application, Infrastructure, API, EF Core, Redis, RabbitMQ |
| Application | `CleanArcStack.Application` | Infrastructure, API, EF Core, Redis, RabbitMQ — use interfaces only |
| Infrastructure | `CleanArcStack.Infrastructure` | API |
| API | `CleanArcStack.API` | Direct DB/cache/queue calls — only DI wiring |

---

## ⚠️ Critical Gotchas

### 1 — Mediator is NOT MediatR

| MediatR | This project |
|---|---|
| `using MediatR;` | `using Mediator;` |
| `ISender` | `IMediator` |
| `Task<T>` in handlers | **`ValueTask<T>`** in handlers |
| `services.AddMediatR(...)` | `services.AddMediator(...)` |

`AddMediator(...)` lives in **API's `DependencyInjection.cs`** — NOT in Application:
```csharp
// src/CleanArcStack.API/DependencyInjection.cs
services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
```
Application's `DependencyInjection.cs` only registers `IPipelineBehavior<,>` (as `AddScoped`) + `AddValidatorsFromAssembly`.

### 2 — ConfigureAwait(false)
- **Infrastructure layer**: required on **every** async call.
- **Application, Domain, API layers**: do NOT add — ASP.NET Core has no `SynchronizationContext`.

### 3 — Result pattern — never throw for expected failures
```csharp
// Return Result<T> from all Application handlers
public async ValueTask<Result<Guid>> Handle(CreateOrderCommand request, CancellationToken ct)
{
    var order = Order.Create(...);
    repository.Add(order);
    await unitOfWork.SaveChangesAsync(ct);
    return order.Id.Value; // implicit conversion T → Result<T>
}

// Error definitions — code in English, message in Turkish
public static readonly Error NotFound = new("Order.NotFound", "Sipariş bulunamadı.");
```

### 4 — TimeProvider, never DateTime.UtcNow
```csharp
// Domain methods receive TimeProvider as parameter
public static Order Create(CustomerId id, TimeProvider time) { ... }
// Allowed only as inline field defaults in BaseEntity / IdentityUser
public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
```

### 5 — Guid.CreateVersion7(), never Guid.NewGuid()

### 6 — MassTransit Outbox is mandatory
Never publish integration events directly from command handlers. Always go through the outbox.

### 7 — AuthErrors messages are currently in English (known inconsistency)
The rule says messages must be in Turkish. New error classes must follow the Turkish rule.

---

## Command / Query Pattern

```csharp
// Command + Validator in the same file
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

Every Command/Query **must** have a paired validator — no exceptions.

---

## Domain Entity Pattern

```csharp
public sealed class Order : AggregateRoot
{
    private readonly List<OrderItem> _items = [];
    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();

    private Order() { } // EF Core

    public static Order Create(CustomerId customerId, TimeProvider time)
    {
        var order = new Order { Id = Guid.CreateVersion7(), ... };
        order.RaiseDomainEvent(new OrderCreatedDomainEvent(order.Id));
        return order;
    }
}
```

- Private/protected constructor + `static Create(...)` factory
- No public setters — state via domain methods
- Strongly typed IDs: `public sealed record OrderId(Guid Value);`
- EF Core config requires `HasConversion(id => id.Value, v => new OrderId(v))`

---

## Controller Pattern

```csharp
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public sealed class OrdersController : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateOrderCommand(request.CustomerId, request.Items), ct);
        return result.IsSuccess
            ? CreatedResponse("GetOrderById", new { id = result.Value }, result.Value)
            : ErrorResponse(result.Error);
    }

    [HttpGet("{id:guid}", Name = "GetOrderById")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        FromResult(await Sender.Send(new GetOrderByIdQuery(id), ct));
}
```

- No try/catch in controllers — `GlobalExceptionHandler` handles unhandled exceptions.
- Always return `ApiResponse<T>` via base class helpers (`OkResponse`, `FromResult`, `PagedResponse`, `ErrorResponse`).
- `[ApiVersion("1.0")]` on every controller.
- `[AllowAnonymous]` explicitly on every public endpoint.

---

## Auth Flow

- **JWT access token** → response body, 1h lifetime, `ClockSkew = TimeSpan.Zero`
- **Refresh token** → `HttpOnly; Secure; SameSite=Strict` cookie, path `/api/v1/auth`, **7-day lifetime** — never in response body; `Secure` relaxed in Development
- **API keys** → stored as SHA-256 hex hash; `ApiKeyMiddleware` validates before JWT auth
- Two schemes: `Bearer` (default) + `ApiKey` (`ApiKeyAuthHandler.SchemeName`)

| Method | Path | Auth | Notes |
|---|---|---|---|
| POST | `/api/v1/auth/login` | Anonymous | Token body + refreshToken cookie |
| POST | `/api/v1/auth/register` | Anonymous | 201 + `{ userId }` |
| POST | `/api/v1/auth/refresh` | Anonymous | Reads cookie — no body |
| POST | `/api/v1/auth/revoke` | Bearer | Deletes cookie |
| GET | `/api/v1/auth/me` | Bearer | Current user profile |

---

## Middleware Order (Program.cs)

```
UseExceptionHandler → UseForwardedHeaders → UseCors("ReactApp")
→ UseMiddleware<CorrelationIdMiddleware> → security headers
→ UseMiddleware<ApiKeyMiddleware> → UseHttpsRedirection (dev only)
→ UseRateLimiter → UseAuthentication → UseAuthorization
→ UseMiddleware<IdempotencyMiddleware> → MapControllers
```

**Do not reorder.** CORS must precede ApiKeyMiddleware so `OPTIONS` preflight passes without an API key.

---

## CORS

Named policy `"ReactApp"` (constant `CleanArcStack.API.DependencyInjection.CorsPolicyName`).

```json
"AllowedOrigins": ["http://localhost:3000"]
```

`AllowCredentials()` is enabled — required for the `refreshToken` cookie.

---

## Pipeline Behaviors (Application layer — `AddScoped`)

Outermost → innermost execution order:
1. `LoggingBehavior`
2. `ValidationBehavior`
3. `PerformanceBehavior`
4. `CachingBehavior` — only applies to queries implementing `ICacheQuery`

Cacheable query:
```csharp
public sealed record GetOrderByIdQuery(Guid OrderId)
    : IRequest<Result<OrderResponse>>, ICacheQuery
{
    public string CacheKey => $"orders:{OrderId}";
    public TimeSpan Expiration => TimeSpan.FromMinutes(10);
}
```

---

## EF Core Configuration

- Always `IEntityTypeConfiguration<T>` — never data annotations on domain entities.
- All configs auto-discovered: `modelBuilder.ApplyConfigurationsFromAssembly(...)` in `OnModelCreating`.
- Strongly typed IDs need `HasConversion`.
- Read queries: **`AsNoTracking()` — no exceptions**.
- `IUnitOfWork.SaveChangesAsync` dispatches domain events before committing.

---

## Naming Conventions

| Artifact | Pattern | Example |
|---|---|---|
| Command | `{Action}{Entity}Command` | `CreateOrderCommand` |
| Query | `{Get\|List\|Search}{Entity}Query` | `GetOrderByIdQuery` |
| Handler | `{Action}{Entity}CommandHandler` | `CreateOrderCommandHandler` |
| Domain Event | `{Entity}{Action}DomainEvent` | `OrderCreatedDomainEvent` |
| Integration Event | `{Entity}{Action}IntegrationEvent` | `OrderCreatedIntegrationEvent` |
| Consumer | `{Entity}{Action}IntegrationEventConsumer` | `OrderCreatedIntegrationEventConsumer` |
| Error class | `{Entity}Errors` (static) | `OrderErrors` |
| Response DTO | `{Entity}Response` | `OrderResponse` |
| EF Config | `{Entity}Configuration` | `OrderConfiguration` |

---

## Code Style (universal)

- `sealed` on all Commands, Queries, Handlers, Validators, Services (unless inheritance needed)
- `record` for Commands, Queries, DTOs, Domain Events, Value Objects, Integration Events
- Primary constructors for DI — no manual field assignment
- `required` on mandatory DTO/settings properties
- File-scoped namespaces — `namespace MyApp.Domain.Entities;`
- Collection expressions `[...]` — never `new List<T> { }`
- `IReadOnlyList<T>` from public methods — never expose `List<T>` directly
- `ArgumentNullException.ThrowIfNull` / `ArgumentException.ThrowIfNullOrWhiteSpace` for guards
- Settings injection: always `IOptions<TSettings>` — never `IConfiguration` in service classes
- Error codes: `"{Entity}.{Reason}"` (English) — descriptions in **Turkish**
- Mapster mapping in Application layer only (static extension methods next to DTOs)

---

## Secrets Management

Sensitive values in `.secrets/` (one value per file, no trailing newline):

```
.secrets/Jwt__Secret
.secrets/ConnectionStrings__DefaultConnection
.secrets/RabbitMQ__Password
.secrets/Elasticsearch__Password
.secrets/MinIO__AccessKey
.secrets/MinIO__SecretKey
.secrets/Apm__SecretToken               # APM Server container
.secrets/Telemetry__ApmSecretToken      # API container — must equal Apm__SecretToken
```

`Program.cs` loads `.secrets/` (repo root, local dev), then `/run/secrets` (Docker). Never put secrets in `.env` or `appsettings.json`.

> `Telemetry__ApmSecretToken` maps to `Telemetry:ApmSecretToken`. Using `Apm__SecretToken` for the API maps to `Apm:SecretToken` (wrong key).

---

## Developer Workflows

```bash
# Build
dotnet build CleanArcStack.sln

# Run all tests
dotnet test CleanArcStack.sln

# Unit tests only
dotnet test tests/CleanArcStack.Unit.Tests/

# Integration tests only
dotnet test tests/CleanArcStack.Integration.Tests/

# Add EF Core migration (run from repo root)
dotnet ef migrations add YYYYMMDD_Description \
  --project src/CleanArcStack.Infrastructure \
  --startup-project src/CleanArcStack.API

# Start all infrastructure
docker compose up -d

# Rebuild API only (after code changes)
docker compose up -d --build api

# API (Docker): http://localhost:5001
# Scalar docs (dev only): http://localhost:PORT/scalar
# Health: /health/live   /health/ready   /health-ui
# Kibana APM: http://localhost:5601 → Observability → APM
```

On startup: `MigrateAsync()` runs automatically, then `RoleSeeder` + `ApiKeySeeder`.

`Program.cs` ends with `public partial class Program;` — required for `WebApplicationFactory<Program>` in integration tests.

---

## Testing Rules

- **Unit tests**: NSubstitute mocks, `FakeTimeProvider`, no real I/O.
- **Integration tests**: Testcontainers always — never `UseInMemoryDatabase` in integration tests.
- `UseInMemoryDatabase` is acceptable only in unit tests for Infrastructure services (e.g. `AuthServiceTests`).
- Start multiple containers in parallel via `Task.WhenAll`.
- Test method naming: `{Method}_{Scenario}_{ExpectedResult}`
- `AssemblyMarker` must exist in every project — required by architecture tests in `tests/CleanArcStack.Unit.Tests/Common/ArchitectureTests.cs`.
- `Guid.CreateVersion7()` in test data — never `Guid.NewGuid()`.

---

## Important File Locations

| File | Purpose |
|---|---|
| `src/CleanArcStack.API/Program.cs` | Startup · secrets loading · middleware order · `public partial class Program;` |
| `src/CleanArcStack.API/DependencyInjection.cs` | `AddMediator` · CORS · rate limiter · health-checks UI |
| `src/CleanArcStack.Infrastructure/DependencyInjection.cs` | All infrastructure registrations |
| `src/CleanArcStack.Application/DependencyInjection.cs` | Pipeline behaviors (`AddScoped`) · `AddValidatorsFromAssembly` |
| `src/CleanArcStack.API/Controllers/ApiControllerBase.cs` | `OkResponse` · `ErrorResponse` · `FromResult` · `PagedResponse` |
| `src/CleanArcStack.API/Controllers/AuthController.cs` | Cookie handling pattern for refresh/revoke |
| `src/CleanArcStack.API/Common/ApiResponse.cs` | `ApiResponse<T>` · `ApiError` · `PaginationMeta` |
| `src/CleanArcStack.Application/Common/Models/Result.cs` | Result pattern |
| `src/CleanArcStack.Application/Features/Auth/` | Auth commands · errors · DTOs |
| `src/CleanArcStack.Infrastructure/Persistence/Configurations/` | EF Core entity configs |
| `src/CleanArcStack.Infrastructure/Settings/TelemetrySettings.cs` | OTel/APM settings |
| `tests/CleanArcStack.Unit.Tests/Common/ArchitectureTests.cs` | Architecture validation tests |
| `tests/CleanArcStack.Integration.Tests/Infrastructure/IntegrationTestFixture.cs` | Testcontainers fixture |

---

## External Services

| Service | Port | Purpose |
|---|---|---|
| PostgreSQL 16 | 5432 | Primary DB |
| Redis 7 | 6379 | Cache + idempotency keys |
| RabbitMQ 3 | 5672 / 15672 | Messaging (management UI: 15672) |
| Elasticsearch 8.12 | 9200 | Search + Serilog log sink |
| Kibana 8.12 | 5601 | Log visualization + APM UI |
| APM Server 8.12 | 8200 | OTLP traces from the API |
| MinIO | 9000 (S3) / 9001 (Console) | Object storage |
| Nginx | 80 (API) / 9080 (MinIO CDN) | Reverse proxy |

**Startup order:** `kibana-setup` → `apm-server` → API (API has `depends_on: apm-server: service_healthy`).

