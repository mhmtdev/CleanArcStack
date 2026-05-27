---
mode: agent
tools:
  - terminal
  - codebase
  - problems
description: "Check Clean Architecture compliance across all layers"
---

Check if the codebase adheres to Clean Architecture dependency rules and project conventions.

## Step 1 — Build

```bash
dotnet build CleanArcStack.sln
```

Report compilation errors. Do not proceed if build fails.

## Step 2 — Architecture tests

```bash
dotnet test tests/CleanArcStack.Unit.Tests/ \
  --filter "FullyQualifiedName~ArchitectureTests" \
  --logger "console;verbosity=normal"
```

These tests use NetArchTest.Rules to verify layer boundaries and that Handlers/Validators are `sealed`.

## Step 3 — Automated scan

Search the codebase for these violations and report each one with file + line number:

**Domain layer** (`src/CleanArcStack.Domain/`):
- `using CleanArcStack.Application` or `using CleanArcStack.Infrastructure` → layer violation
- `Microsoft.EntityFrameworkCore` reference → forbidden
- `DateTime.UtcNow` in method bodies (not field initializers) → use `TimeProvider`
- `Guid.NewGuid()` → must be `Guid.CreateVersion7()`

**Application layer** (`src/CleanArcStack.Application/`):
- `Microsoft.EntityFrameworkCore` → forbidden
- `StackExchange.Redis` → forbidden
- `MassTransit` → forbidden
- `.ConfigureAwait(false)` → must NOT exist in Application layer
- `using MediatR` → must be `using Mediator`
- Handler returning `Task<` instead of `ValueTask<` → wrong return type

**Infrastructure layer** (`src/CleanArcStack.Infrastructure/`):
- async calls without `.ConfigureAwait(false)` → required on every async call
- `.FirstOrDefaultAsync(` without `.AsNoTracking()` in the chain → read without NoTracking

**API layer** (`src/CleanArcStack.API/Controllers/`):
- `try {` block → no try/catch in controllers
- `Ok(` not prefixed by a helper → naked Ok() bypasses ApiResponse envelope
- Missing `[ApiVersion` attribute → required on every controller

## Step 4 — Full test suite

```bash
dotnet test CleanArcStack.sln --logger "console;verbosity=normal"
```

## Report

Provide a structured summary:
- ✅ Passed checks
- ❌ Violations found (file, line, rule)
- ⚠️ Warnings (known inconsistencies such as AuthErrors messages currently in English)

