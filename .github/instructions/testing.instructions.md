---
applyTo: "tests/**,**/*.Tests/**,**/*Tests.cs"
---

# Testing

Stack: **xUnit** + **FluentAssertions** + **NSubstitute** + **Testcontainers** + **NetArchTest.Rules**

Required packages — Unit Tests:
```xml
<PackageReference Include="NetArchTest.Rules" Version="1.3.2" />
<PackageReference Include="Microsoft.Extensions.TimeProvider.Testing" Version="9.1.0" />
<PackageReference Include="NSubstitute" Version="5.3.*" />
<PackageReference Include="FluentAssertions" Version="8.*" />
```

Required packages — Integration Tests:
```xml
<PackageReference Include="Testcontainers.PostgreSql" Version="4.*" />
<PackageReference Include="Testcontainers.Redis" Version="4.*" />
<PackageReference Include="Testcontainers.RabbitMq" Version="4.*" />
<PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="9.*" />
```

---

## Test Method Naming
`{Method}_{Scenario}_{ExpectedResult}`
```
Handle_WhenOrderNotFound_ReturnsFailureResult
Create_WithNegativePrice_ThrowsDomainException
AddItem_WhenOrderIsShipped_ReturnsCannotModifyError
```

---

## Unit Test — Domain

```csharp
public sealed class OrderTests
{
    [Fact]
    public void Create_WithValidCustomerId_RaisesOrderCreatedDomainEvent()
    {
        var customerId = new CustomerId(Guid.CreateVersion7());

        var order = Order.Create(customerId, TimeProvider.System);

        order.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<OrderCreatedDomainEvent>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddItem_WithInvalidQuantity_ThrowsArgumentOutOfRangeException(int qty)
    {
        var order = Order.Create(new CustomerId(Guid.CreateVersion7()), TimeProvider.System);

        var act = () => order.AddItem(new ProductId(Guid.CreateVersion7()), qty, Money.Create(10m, "USD"));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
```

---

## Unit Test — Application Handler

`FakeTimeProvider` comes from `Microsoft.Extensions.TimeProvider.Testing`.

```csharp
public sealed class CreateOrderCommandHandlerTests
{
    private readonly IOrderRepository _repo = Substitute.For<IOrderRepository>();
    private readonly IUnitOfWork _uow       = Substitute.For<IUnitOfWork>();
    private readonly FakeTimeProvider _time = new();
    private readonly CreateOrderCommandHandler _handler;

    public CreateOrderCommandHandlerTests() =>
        _handler = new(_repo, _uow, _time);

    [Fact]
    public async Task Handle_WithValidCommand_AddsOrderAndSaves()
    {
        var command = new CreateOrderCommand(Guid.CreateVersion7(),
            [new CreateOrderItemDto(Guid.CreateVersion7(), 2, 15m, "USD")]);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _repo.Received(1).Add(Arg.Any<Order>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
```

---

## Unit Test — Infrastructure Services

Infrastructure services (e.g. `AuthService`, `JwtTokenService`) may be tested directly in unit tests.
Use `UseInMemoryDatabase` **only** in this context — never in integration tests.

```csharp
public sealed class AuthServiceTests : IDisposable
{
    private readonly AppDbContext _dbContext;

    public AuthServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.CreateVersion7().ToString())
            .Options;
        _dbContext = new AppDbContext(options);
    }

    public void Dispose() => _dbContext.Dispose();
}
```

---

## Unit Test — Private Test Helpers

Use `file`-scoped sealed classes for private test helpers and stubs that must not leak across files.

```csharp
// Only visible within this file — no namespace pollution
file sealed class Mock_UserStore : IUserStore<AppUser>
{
    public Task<IdentityResult> CreateAsync(AppUser user, CancellationToken ct)
        => Task.FromResult(IdentityResult.Success);
    // ... minimal implementation
}
```

---

## NSubstitute vs Concrete Fake

| Situation | Use |
|---|---|
| Simple interface with no behavior | `Substitute.For<T>()` |
| Interface with stateful or complex behavior (e.g. `ICacheService`) | Concrete `sealed class InMemoryXxxService` inside the test file |
| Abstract class (e.g. `UserManager<T>`) | `Substitute.For<T>(ctor args...)` |

---

## Integration Test — Testcontainers

Containers are shared across all tests in the same collection — start them in parallel via `Task.WhenAll`.

```csharp
public sealed class IntegrationTestFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();

    private readonly RedisContainer _redis =
        new RedisBuilder().WithImage("redis:7-alpine").Build();

    private readonly RabbitMqContainer _rabbitMq =
        new RabbitMqBuilder().WithImage("rabbitmq:3-management-alpine").Build();

    public string PostgresConnectionString => _postgres.GetConnectionString();
    public string RedisConnectionString    => _redis.GetConnectionString();
    public string RabbitMqConnectionString => _rabbitMq.GetConnectionString();

    public async Task InitializeAsync()
    {
        // Start all containers in parallel — do not await them sequentially
        await Task.WhenAll(
            _postgres.StartAsync(),
            _redis.StartAsync(),
            _rabbitMq.StartAsync());

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(PostgresConnectionString)
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() =>
        await Task.WhenAll(
            _postgres.DisposeAsync().AsTask(),
            _redis.DisposeAsync().AsTask(),
            _rabbitMq.DisposeAsync().AsTask());
}

// Always declare the collection wiring in the same file as the fixture
[CollectionDefinition(nameof(IntegrationTestCollection))]
public sealed class IntegrationTestCollection : ICollectionFixture<IntegrationTestFixture>;
```

Consuming the fixture in a test class:

```csharp
[Collection(nameof(IntegrationTestCollection))]
public sealed class OrderRepositoryTests(IntegrationTestFixture fixture)
{
    [Fact]
    public async Task AddAsync_PersistsOrder_CanBeReadBack()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.PostgresConnectionString)
            .Options;

        await using var context = new AppDbContext(options);
        // ... test body
    }
}
```

---

## Architecture Tests

Every layer requires an `AssemblyMarker` class for discovery:

```csharp
// Each project root:
namespace CleanArcStack.Domain;
public sealed class AssemblyMarker;
```

Architecture tests live in `Unit.Tests/Common/ArchitectureTests.cs`:

```csharp
public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_ShouldNotDependOn_Application() =>
        Types.InAssembly(typeof(Domain.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.Application")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Application_ShouldNotDependOn_Infrastructure() =>
        Types.InAssembly(typeof(Application.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.Infrastructure")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Handlers_ShouldBeSealed() =>
        Types.InAssembly(typeof(Application.AssemblyMarker).Assembly)
            .That().HaveNameEndingWith("Handler")
            .Should().BeSealed()
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Validators_ShouldBeSealed() =>
        Types.InAssembly(typeof(Application.AssemblyMarker).Assembly)
            .That().HaveNameEndingWith("Validator")
            .Should().BeSealed()
            .GetResult().IsSuccessful.Should().BeTrue();
}
```

---

## Rules

- **Unit tests**: no real I/O — NSubstitute mocks or concrete fakes; `FakeTimeProvider` for time-dependent logic.
- **Integration tests**: Testcontainers always — never `UseInMemoryDatabase` in integration tests.
- `UseInMemoryDatabase` is acceptable only in unit tests testing Infrastructure services directly (e.g. `AuthServiceTests`).
- **Architecture tests**: run on every build — validate layer dependency rules.
- `[Theory]` + `[InlineData]` for boundary conditions.
- Arrange / Act / Assert separated by blank lines. Section comments (`// Arrange` etc.) are acceptable shorthand but not required.
- One assertion concept per test.
- Never mock `DbContext` — use a real DB via Testcontainers in integration tests.
- Test collection fixtures share containers across tests in the same collection.
- Start multiple containers in parallel via `Task.WhenAll` — never sequentially.
- `[CollectionDefinition]` must be declared in the same file as `ICollectionFixture<T>`.
- `AssemblyMarker` must exist in every project — required by architecture tests.
- Use `file`-scoped helper classes for private test stubs that must not leak across files.
- Use `Guid.CreateVersion7()` in test data — never `Guid.NewGuid()`.

