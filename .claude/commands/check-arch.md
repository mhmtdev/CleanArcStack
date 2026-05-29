# /project:check-arch

Check if the codebase adheres to Clean Architecture dependency rules and project conventions.

## 1 — Build & compile

```bash
dotnet build CleanArcStack.sln
```

Fix all errors before proceeding.

## 2 — Architecture tests

```bash
dotnet test tests/CleanArcStack.Unit.Tests/ --filter "FullyQualifiedName~ArchitectureTests" --logger "console;verbosity=normal"
```

These tests use NetArchTest.Rules to verify:
- Domain does not depend on Application/Infrastructure/API
- Application does not depend on Infrastructure/API
- All Handlers are `sealed`
- All Validators are `sealed`

## 3 — Manual checklist

Review the following automatically:

**Domain layer** — scan `src/CleanArcStack.Domain/`:
- [ ] No `using CleanArcStack.Application` or `using CleanArcStack.Infrastructure` in any file
- [ ] No EF Core references (`using Microsoft.EntityFrameworkCore`)
- [ ] No `DateTime.UtcNow` in domain methods (only allowed in field initializers)
- [ ] No `Guid.NewGuid()` — must be `Guid.CreateVersion7()`

**Application layer** — scan `src/CleanArcStack.Application/`:
- [ ] No `using Microsoft.EntityFrameworkCore`
- [ ] No `using StackExchange.Redis`
- [ ] No `using MassTransit`
- [ ] No `ConfigureAwait(false)` calls
- [ ] Every `IRequest<Result<T>>` handler has a paired `AbstractValidator<T>`
- [ ] All handlers return `ValueTask<T>` (Mediator, not MediatR)

**Infrastructure layer** — scan `src/CleanArcStack.Infrastructure/`:
- [ ] Every `async` call has `.ConfigureAwait(false)`
- [ ] No business logic in consumers (dispatch to Application via `IMediator`)
- [ ] All read queries use `AsNoTracking()`

**API layer** — scan `src/CleanArcStack.API/Controllers/`:
- [ ] No try/catch blocks
- [ ] All controllers inherit `ApiControllerBase`
- [ ] Every controller has `[ApiVersion("1.0")]`
- [ ] Every public endpoint has `[AllowAnonymous]`
- [ ] Every endpoint returns `ApiResponse<T>` via base helpers

## 4 — Run all tests

```bash
dotnet test CleanArcStack.sln --logger "console;verbosity=normal"
```

Report any failing tests with the error message.

