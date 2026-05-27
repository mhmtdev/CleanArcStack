using NetArchTest.Rules;
using FluentAssertions;

namespace CleanArcStack.Unit.Tests.Common;

public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_ShouldNotDependOn_Application() =>
        Types.InAssembly(typeof(Domain.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.Application")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Domain_ShouldNotDependOn_Infrastructure() =>
        Types.InAssembly(typeof(Domain.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.Infrastructure")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Domain_ShouldNotDependOn_API() =>
        Types.InAssembly(typeof(Domain.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.API")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Application_ShouldNotDependOn_Infrastructure() =>
        Types.InAssembly(typeof(Application.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.Infrastructure")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Application_ShouldNotDependOn_API() =>
        Types.InAssembly(typeof(Application.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.API")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact]
    public void Infrastructure_ShouldNotDependOn_API() =>
        Types.InAssembly(typeof(Infrastructure.AssemblyMarker).Assembly)
            .Should().NotHaveDependencyOn("CleanArcStack.API")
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

