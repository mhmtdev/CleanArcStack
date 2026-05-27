# AGENTS.md — CleanArcStack (KresTakip)

## Architecture Overview
Clean Architecture: **Domain → Application → Infrastructure → API** (strict one-way dependency).
- **Domain** (`CleanArcStack.Domain`): entities, value objects, domain events, repository interfaces — zero NuGet dependencies.
- **Application** (`CleanArcStack.Application`): CQRS handlers, validators, pipeline behaviors, application interfaces — no EF Core, Redis, or RabbitMQ.
- **Infrastructure** (`CleanArcStack.Infrastructure`): EF Core + PostgreSQL, Redis, MassTransit/RabbitMQ, Elasticsearch, MinIO, Identity/JWT, OpenTelemetry.
- **API** (`CleanArcStack.API`): thin controllers dispatching to Mediator; all DI wiring in `DependencyInjection.cs`.

## CQRS: Mediator (NOT MediatR)
This project uses **Martinothamar/Mediator** (source-generator based) — API is similar to MediatR but with critical differences:

| MediatR | This project |
|---|---|
| `ISender` | `IMediator` |
| `Task<T>` in handlers | **`ValueTask<T>`** in handlers |
| `services.AddMediatR(...)` | `services.AddMediator(...)` |

`AddMediator(...)` is registered in **API's `DependencyInjection.cs`** (not Application):
```csharp
// src/CleanArcStack.API/DependencyInjection.cs
services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
```

Application's `DependencyInjection.cs` only registers pipeline behaviors + validators via `AddValidatorsFromAssembly`.

Controllers inherit `ApiControllerBase` which exposes `Sender` (typed `IMediator`) via lazy service locator:
```csharp
protected IMediator Sender
    => _mediator ??= HttpContext.RequestServices.GetRequiredService<IMediator>();
```

## Key Patterns

### Command + Validator in the same file
```csharp
// src/Application/Features/Auth/Commands/LoginCommand.cs
public sealed record LoginCommand(string Email, string Password) : IRequest<Result<AuthResponse>>;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator() { RuleFor(x => x.Email).NotEmpty().EmailAddress(); }
}
```

### Result Pattern
`Result<T>` / `Result` — never throw for expected failures. Error codes in English, messages in **Turkish**:
```csharp
public static readonly Error NotFound = new("Auth.UserNotFound", "Kullanıcı bulunamadı.");
```

### ConfigureAwait(false) rule
- **Infrastructure layer**: add `ConfigureAwait(false)` on every async call.
- **All other layers**: do NOT add `ConfigureAwait(false)`.

### Strongly Typed IDs
```csharp
public sealed record UserId(Guid Value);
// EF Core config requires HasConversion — see Persistence/Configurations/
```

## Auth Flow
- **JWT access token** → response body (1h lifetime, `ClockSkew = TimeSpan.Zero`)
- **Refresh token** → `HttpOnly; Secure; SameSite=Strict` cookie at path `/api/v1/auth`, **7-day lifetime** — never in body; `Secure` is relaxed in Development so HTTP (localhost) works
- **API keys** → stored as SHA-256 hex hash; validated via `ApiKeyMiddleware` (runs before authentication)
- Two auth schemes: `Bearer` (default) + `ApiKey` (`ApiKeyAuthHandler.SchemeName`)

Auth endpoints (`/api/v1/auth`):
| Method | Path | Auth | Notes |
|---|---|---|---|
| POST | `/login` | Anonymous | Returns token body + sets `refreshToken` cookie |
| POST | `/register` | Anonymous | Returns `{ userId }` with 201 |
| POST | `/refresh` | Anonymous | Reads `refreshToken` cookie — no body param |
| POST | `/revoke` | Bearer | Deletes `refreshToken` cookie |
| GET | `/me` | Bearer | Returns current user profile |

`refresh` and `revoke` read the `refreshToken` cookie directly — no `CancellationToken`-bearing body parameters.

## Secrets Management
Sensitive values live in `.secrets/` (one value per file, no trailing newline) — never in `.env` or `appsettings.json`.
```
.secrets/Jwt__Secret
.secrets/ConnectionStrings__DefaultConnection
.secrets/RabbitMQ__Password
.secrets/Elasticsearch__Password
.secrets/MinIO__AccessKey
.secrets/MinIO__SecretKey
.secrets/Apm__SecretToken               # APM Server container reads this via shell export
.secrets/Telemetry__ApmSecretToken      # API container reads this via AddKeyPerFile
```
`Program.cs` loads `.secrets/` first (local dev), then `/run/secrets` (Docker).

> `Apm__SecretToken` and `Telemetry__ApmSecretToken` must contain the **same value**.
> The file name must match the exact config key path — `Telemetry__ApmSecretToken` maps to
> `Telemetry:ApmSecretToken` → `TelemetrySettings.ApmSecretToken`. Using `Apm__SecretToken`
> for the API would map to `Apm:SecretToken` (wrong key) and the token would never be sent.

## Developer Workflows

```bash
# Build
dotnet build CleanArcStack.sln

# Run all tests
dotnet test CleanArcStack.sln

# Run only unit tests
dotnet test tests/CleanArcStack.Unit.Tests/

# Add EF Core migration (from repo root)
dotnet ef migrations add YYYYMMDD_Description \
  --project src/CleanArcStack.Infrastructure \
  --startup-project src/CleanArcStack.API

# Start full infrastructure (PostgreSQL, Redis, RabbitMQ, ES, Kibana, APM, MinIO, Nginx)
docker compose up -d

# Rebuild and restart only the API (after code changes)
docker compose up -d --build api

# API available at http://localhost:5001 (via Docker) or https://localhost:PORT (local)
# Scalar API docs: http://localhost:PORT/scalar  (Development only)
# Health: /health/live  /health/ready  /health-ui
# APM traces: Kibana → Observability → APM → Services → CleanArcStack.API
```

On startup, the API automatically runs `db.Database.MigrateAsync()` and seeds roles + API keys.

`Program.cs` ends with `public partial class Program;` — required for integration tests using `WebApplicationFactory<Program>`.

## Pipeline Behavior Order
Registered in `Application/DependencyInjection.cs` as **`AddScoped`** — outermost first:
1. `LoggingBehavior` → 2. `ValidationBehavior` → 3. `PerformanceBehavior` → 4. `CachingBehavior`

Cacheable queries implement `ICacheQuery` (defines `CacheKey` + `Expiration`).

## CORS
Named policy `"ReactApp"` (constant `DependencyInjection.CorsPolicyName`). Origins read from `AllowedOrigins` config array; `AllowCredentials()` is enabled (required for the `refreshToken` cookie).
```json
// appsettings.json
"AllowedOrigins": ["http://localhost:3000"]
```
`UseCors(...)` runs **before** `ApiKeyMiddleware` so CORS preflight (`OPTIONS`) passes without an API key.

## Middleware Order (Program.cs)
```
UseExceptionHandler → UseForwardedHeaders → UseCors → UseMiddleware<CorrelationIdMiddleware>
→ security headers → UseMiddleware<ApiKeyMiddleware> → UseHttpsRedirection (dev only)
→ UseRateLimiter → UseAuthentication → UseAuthorization → UseMiddleware<IdempotencyMiddleware>
→ MapControllers
```
Rate limiting uses a global IP-partitioned limiter (100 req/min) plus a named `"auth"` policy (10 req/min) applied via `[EnableRateLimiting("auth")]` on auth endpoints.

## External Services (docker-compose)
| Service | Port | Purpose |
|---|---|---|
| PostgreSQL 16 | 5432 | Primary DB |
| Redis 7 | 6379 | Cache + idempotency keys |
| RabbitMQ 3 | 5672 / 15672 | Messaging (management UI at 15672) |
| Elasticsearch 8.12 | 9200 | Search + Serilog log sink |
| Kibana 8.12 | 5601 | Log visualization + APM UI |
| APM Server 8.12 | 8200 | Receives OTLP traces from the API |
| MinIO | 9000 (S3) / 9001 (Console) | Object storage (photos, files) |
| Nginx | 80 (API) / 9080 (MinIO CDN) | Reverse proxy |

**Startup dependency order:** `kibana-setup` (one-shot: sets `kibana_system` password + installs APM Fleet integration) must complete before `apm-server` starts. The API waits for `apm-server: service_healthy`.

MassTransit Outbox (PostgreSQL-backed) is mandatory — never publish integration events directly from handlers.

## OpenTelemetry
- Traces sent to Elastic APM Server via OTLP/HTTP (`http://apm-server:8200/v1/traces`)
- Auto-instruments: ASP.NET Core, EF Core, HttpClient, MassTransit, Redis
- Enabled only when `Telemetry__ApmServerUrl` env var is set (skipped in local dev)
- Log–trace correlation via `Serilog.Enrichers.Span` — `TraceId` + `SpanId` in every log entry
- View traces: Kibana → Observability → APM → Services → **CleanArcStack.API**

## Important File Locations
- `src/CleanArcStack.API/Program.cs` — startup, secrets loading, middleware order; ends with `public partial class Program;`
- `src/CleanArcStack.API/DependencyInjection.cs` — API DI: `AddMediator`, CORS (`"ReactApp"`), rate limiter, health-checks UI
- `src/CleanArcStack.Infrastructure/DependencyInjection.cs` — all infrastructure registrations
- `src/CleanArcStack.Infrastructure/Settings/TelemetrySettings.cs` — OTel/APM settings
- `src/CleanArcStack.Application/DependencyInjection.cs` — pipeline behaviors (`AddScoped`) + `AddValidatorsFromAssembly`
- `src/CleanArcStack.Application/Common/Behaviors/` — pipeline behaviors
- `src/CleanArcStack.Application/Common/Models/Result.cs` — Result pattern implementation
- `src/CleanArcStack.API/Controllers/ApiControllerBase.cs` — base controller with `OkResponse`, `ErrorResponse`, `FromResult`, `PagedResponse`
- `src/CleanArcStack.API/Controllers/AuthController.cs` — auth endpoints with cookie handling pattern
- `src/CleanArcStack.Infrastructure/Persistence/Configurations/` — EF Core entity configs (strongly-typed ID conversions, indexes)

## Naming Quick Reference
| Artifact | Pattern |
|---|---|
| Command/Query | `CreateChildCommand`, `GetChildByIdQuery` |
| Handler | `CreateChildCommandHandler` |
| Domain Event | `ChildEnrolledDomainEvent` |
| Integration Event | `ChildEnrolledIntegrationEvent` |
| Consumer | `ChildEnrolledIntegrationEventConsumer` |
| Error class | `ChildErrors` (static, in `Application/Features/{Feature}/`) |
| Response DTO | `ChildResponse` |
| EF Config | `ChildConfiguration : IEntityTypeConfiguration<Child>` |
