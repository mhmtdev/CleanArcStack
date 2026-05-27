# /project:add-feature

Add a complete vertical slice for a new feature: **$ARGUMENTS**

Follow this exact order. Stop and confirm after each layer if changes are non-trivial.

---

## 1 — Domain layer (`src/CleanArcStack.Domain/`)

If a new entity is needed:

1. **Strongly typed ID**: `src/Domain/Entities/{Entity}Id.cs`
   ```csharp
   public sealed record {Entity}Id(Guid Value);
   ```

2. **Entity**: `src/Domain/Entities/{Entity}.cs`
   - Inherit `AggregateRoot` (aggregates) or `BaseEntity` (child entities)
   - Private/protected constructor + `static Create(...)` factory receiving `TimeProvider`
   - No public setters; state changes via domain methods
   - Private `List<T>` collections exposed as `IReadOnlyList<T>`
   - Call `RaiseDomainEvent(...)` inside factory/domain methods
   - Use `Guid.CreateVersion7()` — never `Guid.NewGuid()`
   - Throw `DomainException` for invariant violations (non-recoverable)
   - Return `Result` for recoverable failures

3. **Domain event**: `src/Domain/Events/{Entity}{Action}DomainEvent.cs`
   ```csharp
   public sealed record {Entity}{Action}DomainEvent(Guid {Entity}Id) : IDomainEvent;
   ```

4. **Repository interface**: `src/Domain/Repositories/I{Entity}Repository.cs`
   - `void Add/Update/Remove` (not async — flushed by `IUnitOfWork.SaveChangesAsync`)
   - `Task<{Entity}?> GetByIdAsync({Entity}Id id, CancellationToken ct = default)`
   - Return `IReadOnlyList<T>` from collection queries

5. **Error class** (if needed): `src/Domain/` or leave in Application — see below

---

## 2 — Application layer (`src/CleanArcStack.Application/Features/{FeatureName}/`)

Create this folder structure:
```
Features/{FeatureName}/
├── Commands/
│   └── {Action}{Entity}Command.cs      # Command record + Validator in same file
├── Queries/
│   └── Get{Entity}ByIdQuery.cs         # Query record + Validator in same file
├── EventHandlers/
│   └── {Entity}{Action}DomainEventHandler.cs
├── DTOs/
│   └── {Entity}Response.cs             # + Mapster extension method ToResponse()
└── {Entity}Errors.cs                   # static error definitions
```

**Rules:**
- Handler return type: `ValueTask<Result<T>>` (not `Task`)
- Every Command/Query must have a paired `AbstractValidator<T>` in the same file
- Error messages in **Turkish**, codes in English: `new("Entity.Reason", "Türkçe mesaj.")`
- Mapster mapping: static extension method next to the DTO
  ```csharp
  public static {Entity}Response ToResponse(this {Entity} entity) => ...
  ```
- Integration event contract (sealed record with `EventId` + `OccurredOn`) if messaging needed
- Publisher interface (`I{Entity}EventPublisher`) if messaging needed

---

## 3 — Infrastructure layer (`src/CleanArcStack.Infrastructure/`)

1. **EF Core config**: `Persistence/Configurations/{Entity}Configuration.cs`
   - `internal sealed class {Entity}Configuration : IEntityTypeConfiguration<{Entity}>`
   - `HasConversion` for strongly typed ID
   - `AsNoTracking()` NOT here — belongs on read queries
   - Composite indexes for common query patterns

2. **Repository implementation**: `Persistence/Repositories/{Entity}Repository.cs`
   - `internal sealed class {Entity}Repository : I{Entity}Repository`
   - All read paths: `AsNoTracking()`
   - DTO projections with `Select(...)` on list queries
   - `ConfigureAwait(false)` on every async call

3. **Migration** (after entity config is done):
   ```bash
   dotnet ef migrations add YYYYMMDD_{FeatureName} \
     --project src/CleanArcStack.Infrastructure \
     --startup-project src/CleanArcStack.API
   ```

4. **Register repository** in `DependencyInjection.cs` under `AddPersistence`:
   ```csharp
   services.AddScoped<I{Entity}Repository, {Entity}Repository>();
   ```

5. **Integration event consumer** (if needed): `Messaging/Consumers/{Entity}{Action}IntegrationEventConsumer.cs`
   - Check idempotency via Redis at the top of `Consume`
   - Dispatch to Application via `IMediator`
   - Throw on failure to trigger MassTransit retry

---

## 4 — API layer (`src/CleanArcStack.API/Controllers/`)

Create `{FeatureName}Controller.cs`:
```csharp
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public sealed class {Feature}Controller : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Create{Entity}Request request, CancellationToken ct)
    {
        var result = await Sender.Send(new Create{Entity}Command(...), ct);
        return result.IsSuccess
            ? CreatedResponse("Get{Entity}ById", new { id = result.Value }, result.Value)
            : ErrorResponse(result.Error);
    }

    [HttpGet("{id:guid}", Name = "Get{Entity}ById")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        FromResult(await Sender.Send(new Get{Entity}ByIdQuery(id), ct));
}
```

Request DTO: `src/CleanArcStack.API/` is a thin dispatcher — request DTOs can live in Application or be simple records in the controller file.

---

## 5 — Unit Tests (`tests/CleanArcStack.Unit.Tests/`)

Create `{FeatureName}/` directory with:
- `{Entity}Tests.cs` — domain entity behaviour (factory, invariants, domain events)
- `Create{Entity}CommandHandlerTests.cs` — handler with NSubstitute mocks

Test naming: `{Method}_{Scenario}_{ExpectedResult}`

---

## Checklist before finishing

- [ ] Strongly typed ID has `HasConversion` in EF config
- [ ] Every Command/Query has a validator
- [ ] Migration created and named `YYYYMMDD_{Description}`
- [ ] Repository registered in `AddPersistence`
- [ ] Error messages in Turkish
- [ ] `ConfigureAwait(false)` on Infrastructure async calls
- [ ] `AsNoTracking()` on read paths
- [ ] `Guid.CreateVersion7()` in test data
- [ ] `[AllowAnonymous]` on any public endpoints
- [ ] `AssemblyMarker` exists in any new project (unlikely for features)

