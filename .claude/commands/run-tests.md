# /project:run-tests

Run tests for: **$ARGUMENTS** (leave empty to run all)

## Commands

```bash
# All tests
dotnet test CleanArcStack.sln --logger "console;verbosity=normal"

# Unit tests only (fast, no containers)
dotnet test tests/CleanArcStack.Unit.Tests/ --logger "console;verbosity=normal"

# Integration tests only (requires Docker — starts Testcontainers automatically)
dotnet test tests/CleanArcStack.Integration.Tests/ --logger "console;verbosity=normal"

# Single test class
dotnet test tests/CleanArcStack.Unit.Tests/ --filter "FullyQualifiedName~$ARGUMENTS"

# Tests in a specific file/namespace
dotnet test CleanArcStack.sln --filter "FullyQualifiedName~$ARGUMENTS"

# With coverage (optional)
dotnet test CleanArcStack.sln --collect:"XPlat Code Coverage"
```

## Test Project Structure

```
tests/
├── CleanArcStack.Unit.Tests/
│   ├── Api/              # GlobalExceptionHandlerTests, IdempotencyMiddlewareTests
│   ├── Auth/             # ApiKeyAuthHandlerTests, AuthServiceTests, JwtTokenServiceTests
│   └── Common/           # ArchitectureTests (NetArchTest), ResultTests
└── CleanArcStack.Integration.Tests/
    └── Infrastructure/   # IntegrationTestFixture (Testcontainers: PostgreSQL + Redis + RabbitMQ)
```

## Rules to follow when writing tests

- Naming: `{Method}_{Scenario}_{ExpectedResult}`
- `Guid.CreateVersion7()` in test data — never `Guid.NewGuid()`
- Unit tests: NSubstitute mocks or concrete in-file fakes (`file sealed class`)
- Integration tests: Testcontainers always (`postgres:16-alpine`, `redis:7-alpine`, `rabbitmq:3-management-alpine`)
- Never mock `DbContext` — use a real DB via Testcontainers
- `UseInMemoryDatabase` only in unit tests for Infrastructure services (e.g. `AuthServiceTests`)
- Start multiple containers in parallel: `await Task.WhenAll(...StartAsync())`
- `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing`
- Architecture tests must pass — they validate layer dependency rules

## Infrastructure Setup (integration tests)

Docker must be running for integration tests. Testcontainers pulls images automatically on first run.

```bash
# Ensure Docker is running
docker info

# Run integration tests
dotnet test tests/CleanArcStack.Integration.Tests/
```

