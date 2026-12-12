using Arcanic.Repository.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

// The registry is process-wide, so these tests use types of their own, which no other test resolves.
public sealed class RepositoryDecoratorsTests
{
    [Fact]
    public void Resolve_WithARegisteredDecorator_WrapsTheRepository()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddScoped<Greeter>();
        RepositoryInstrumentation.RegisterDecorator(typeof(IGreeter), typeof(Greeter), static greeter => new LoudGreeter((IGreeter)greeter));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var resolved = RepositoryDecorators.Resolve(scope.ServiceProvider, typeof(IGreeter), typeof(Greeter));

        // Assert
        var decorator = Assert.IsType<LoudGreeter>(resolved);
        Assert.Same(scope.ServiceProvider.GetRequiredService<Greeter>(), decorator.Inner);
        Assert.Equal("HELLO", decorator.Greet());
    }

    [Fact]
    public void Resolve_WithoutADecorator_ReturnsTheRepository()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddScoped<Farewell>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var resolved = RepositoryDecorators.Resolve(scope.ServiceProvider, typeof(IGreeter), typeof(Farewell));

        // Assert
        Assert.Same(scope.ServiceProvider.GetRequiredService<Farewell>(), resolved);
    }

    [Fact]
    public void RegisterDecorator_WithANullArgument_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => RepositoryInstrumentation.RegisterDecorator(null!, typeof(Greeter), static greeter => greeter));
        Assert.Throws<ArgumentNullException>(() => RepositoryInstrumentation.RegisterDecorator(typeof(IGreeter), null!, static greeter => greeter));
        Assert.Throws<ArgumentNullException>(() => RepositoryInstrumentation.RegisterDecorator(typeof(IGreeter), typeof(Greeter), null!));
    }

    private interface IGreeter
    {
        string Greet();
    }

    private sealed class Greeter : IGreeter
    {
        public string Greet() => "hello";
    }

    private sealed class Farewell : IGreeter
    {
        public string Greet() => "goodbye";
    }

    private sealed class LoudGreeter(IGreeter inner) : IGreeter
    {
        public IGreeter Inner => inner;

        public string Greet() => inner.Greet().ToUpperInvariant();
    }
}
