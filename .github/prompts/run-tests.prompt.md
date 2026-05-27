---
mode: agent
tools:
  - terminal
  - codebase
  - problems
description: "Run tests and report results"
---

Run tests for: **${input:filter:all}**

## Commands

```bash
# All tests
dotnet test CleanArcStack.sln --logger "console;verbosity=normal"

# Unit tests only (fast, no containers needed)
dotnet test tests/CleanArcStack.Unit.Tests/ --logger "console;verbosity=normal"

# Integration tests only (requires Docker)
dotnet test tests/CleanArcStack.Integration.Tests/ --logger "console;verbosity=normal"

# Filtered (by class name or namespace)
dotnet test CleanArcStack.sln --filter "FullyQualifiedName~${input:filter}" --logger "console;verbosity=normal"
```

Run the appropriate command based on the filter input, then:
1. Report total passed / failed / skipped counts
2. For each failing test, show the test name, failure message, and stack trace (first 5 lines)
3. If architecture tests fail, explain which layer dependency rule was violated

## Test Project Structure

```
tests/
├── CleanArcStack.Unit.Tests/
│   ├── Api/      GlobalExceptionHandlerTests, IdempotencyMiddlewareTests
│   ├── Auth/     ApiKeyAuthHandlerTests, AuthServiceTests, JwtTokenServiceTests
│   └── Common/   ArchitectureTests (NetArchTest), ResultTests
└── CleanArcStack.Integration.Tests/
    └── Infrastructure/   IntegrationTestFixture (Testcontainers)
```

Integration tests require Docker to be running — Testcontainers starts `postgres:16-alpine`, `redis:7-alpine`, `rabbitmq:3-management-alpine` automatically.

