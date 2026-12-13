using System.Diagnostics;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.Tests.Data;
using Arcanic.Repository.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Tests;

[Collection(TelemetryCollection.Name)]
public sealed class UnitOfWorkTests : IDisposable
{
    private readonly TelemetryCollector _telemetry = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _telemetry.Dispose();

    [Fact]
    public async Task SaveChangesAsync_WithASession_SavesThroughIt()
    {
        // Arrange
        var session = new FakeSession();
        await using var provider = BuildProvider(repositories => repositories.UseDbSession(_ => session));
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        scope.ServiceProvider.GetRequiredService<IDbSession>().Stage(static (_, _, _) => Task.FromResult(1));

        // Act
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(1, written);
        Assert.Equal(1, session.Saves);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenListened_RecordsASpanNamedAfterTheSessionContext()
    {
        // Arrange
        await using var provider = BuildProvider(static repositories => repositories.UseDbSession<FakeSession>());
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        var span = _telemetry.Span("SaveChanges FakeSession");
        Assert.Equal(typeof(FakeSession).FullName, span.GetTagItem("arcanic.repository.context.type"));
        Assert.Equal(0, span.GetTagItem("arcanic.repository.save.entries_written"));

        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.Equal(typeof(FakeSession).FullName, measurement.Tags["arcanic.repository.context.type"]);
    }

    [Fact]
    public async Task SaveChangesAsync_SessionFails_RecordsTheErrorAndThrows()
    {
        // Arrange
        var session = new FakeSession { FailWith = new InvalidOperationException("boom") };
        await using var provider = BuildProvider(repositories => repositories.UseDbSession(_ => session));
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        var span = _telemetry.Span("SaveChanges FakeSession");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, span.GetTagItem("error.type"));
    }

    [Fact]
    public async Task SaveChangesAsync_WithoutASession_ThrowsNamingTheRegistrations()
    {
        // Arrange
        await using var provider = BuildProvider(static _ => { });
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        Assert.Contains("UseEntityFrameworkCore<TDbContext>()", exception.Message, StringComparison.Ordinal);
        Assert.Contains("UseDapper(...)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TransactionMethods_WithASession_GoThroughIt()
    {
        // Arrange
        var session = new FakeSession();
        await using var provider = BuildProvider(repositories => repositories.UseDbSession(_ => session));
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var activeBefore = unitOfWork.HasActiveTransaction;
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        var activeAfterBegin = unitOfWork.HasActiveTransaction;
        await unitOfWork.CommitTransactionAsync(CancellationToken);
        var activeAfterCommit = unitOfWork.HasActiveTransaction;
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await unitOfWork.RollbackTransactionAsync(CancellationToken);

        // Assert
        Assert.False(activeBefore);
        Assert.True(activeAfterBegin);
        Assert.False(activeAfterCommit);
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(["Begin", "Commit", "Begin", "Rollback"], session.TransactionCalls);
    }

    [Fact]
    public async Task BeginTransactionAsync_WithoutASession_ThrowsNamingTheRegistrations()
    {
        // Arrange
        await using var provider = BuildProvider(static _ => { });
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginTransactionAsync(CancellationToken));

        // Assert
        Assert.Contains("UseEntityFrameworkCore<TDbContext>()", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetRepository_WithoutASession_ReturnsTheRepository()
    {
        // Arrange
        await using var provider = BuildProvider(static repositories => repositories.AddRepository<ThingReadRepository>());
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var thingReadRepository = unitOfWork.GetRepository<IThingReadRepository>();

        // Assert
        Assert.Same(scope.ServiceProvider.GetRequiredService<ThingReadRepository>(), thingReadRepository);
        Assert.Equal(1, await thingReadRepository.CountAsync(CancellationToken));
    }

    private static ServiceProvider BuildProvider(Action<IArcanicRepositoryBuilder> configure)
    {
        var services = new ServiceCollection();
        configure(services.AddArcanicRepository());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
