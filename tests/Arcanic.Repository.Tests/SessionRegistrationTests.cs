using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Tests.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Tests;

public sealed class SessionRegistrationTests
{
    [Fact]
    public void AddArcanicRepository_RegistersAScopedUnitOfWork()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddArcanicRepository();
        services.AddArcanicRepository();

        // Assert
        var descriptor = Assert.Single(services, static service => service.ServiceType == typeof(IUnitOfWork));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void UseDbSession_RegistersAScopedSession()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddArcanicRepository().UseDbSession<FakeSession>();

        // Assert
        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var session = first.ServiceProvider.GetRequiredService<IDbSession>();
        Assert.IsType<FakeSession>(session);
        Assert.Same(session, first.ServiceProvider.GetRequiredService<IDbSession>());
        Assert.NotSame(session, second.ServiceProvider.GetRequiredService<IDbSession>());
    }

    [Fact]
    public void UseDbSession_SameSessionTwice_RegistersItOnce()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddArcanicRepository().UseDbSession<FakeSession>().UseDbSession(static _ => new FakeSession());

        // Assert
        Assert.Single(services, static service => service.ServiceType == typeof(IDbSession));
    }

    [Fact]
    public void UseDbSession_AnotherSession_Throws()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository().UseDbSession<FakeSession>();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => builder.UseDbSession<OtherSession>());

        // Assert
        Assert.Contains(typeof(FakeSession).FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(OtherSession).FullName!, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UseDbSession_WithANullArgument_Throws()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => builder.UseDbSession<FakeSession>(null!));
        Assert.Throws<ArgumentNullException>(() => ((IArcanicRepositoryBuilder)null!).UseDbSession<FakeSession>());
    }
}
