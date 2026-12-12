using System.Data;
using System.Data.Common;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Tests.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

// An application on EF Core whose Dapper read repositories have a connection of their own:
// UseEntityFrameworkCore<StoreDbContext>().UseDapper(connectionFactory), in either order.
public sealed class SeparateReadConnectionTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseDapper_NextToEntityFrameworkCore_ReadsOnItsConnectionAndSavesThroughTheDbContext(bool dapperFirst)
    {
        // Arrange
        await using var provider = _database.BuildMixedProviderWithReadConnection(dapperFirst);
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var dbContextConnection = scope.ServiceProvider.GetRequiredService<StoreDbContext>().Database.GetDbConnection();

        // Act
        var connection = await session.GetOpenConnectionAsync(CancellationToken);
        var readConnection = await session.GetOpenReadConnectionAsync(CancellationToken);

        // Assert
        Assert.Equal(typeof(StoreDbContext), session.ContextType);
        Assert.Same(dbContextConnection, connection);
        Assert.NotSame(dbContextConnection, readConnection);
        Assert.IsType<SqliteConnection>(readConnection);
        Assert.Null(session.ReadTransaction);
    }

    [Fact]
    public async Task ReadRepository_ReadsWhatTheUnitOfWorkSaved()
    {
        // Arrange
        await using var provider = _database.BuildMixedProviderWithReadConnection();
        await using (var writeScope = provider.CreateAsyncScope())
        {
            var unitOfWork = writeScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Call Ada"), CancellationToken);
            await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
            await unitOfWork.SaveChangesAsync(CancellationToken);
        }

        await using var readScope = provider.CreateAsyncScope();

        // Act
        var names = await readScope.ServiceProvider.GetRequiredService<ICustomerReadRepository>().ListNamesAsync(CancellationToken);

        // Assert
        Assert.Equal(["Ada"], names);
        Assert.Equal(1, _database.Count("Note"));
    }

    [Fact]
    public async Task WriteRepository_KeepsTheDbContextsTransaction_SoAFailedWriteRollsBackTheEntityFrameworkCoreChanges()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Taken')");
        await using var provider = _database.BuildMixedProviderWithReadConnection();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Call Ada"), CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(2, "Taken"), CancellationToken);

        // Act
        await Assert.ThrowsAsync<SqliteException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        Assert.Equal(0, _database.Count("Note"));
        Assert.Equal(1, _database.Count("Customer"));
    }

    [Fact]
    public async Task ReadConnection_IsDisposedWithTheScope()
    {
        // Arrange
        await using var provider = _database.BuildMixedProviderWithReadConnection();
        DbConnection readConnection;
        await using (var scope = provider.CreateAsyncScope())
        {
            readConnection = await scope.ServiceProvider.GetRequiredService<IDbSession>().GetOpenReadConnectionAsync(CancellationToken);
            Assert.Equal(ConnectionState.Open, readConnection.State);
        }

        // Act & Assert: the scope has ended.
        Assert.Equal(ConnectionState.Closed, readConnection.State);
    }

    [Fact]
    public void UseDapper_TwiceWithTheSameConnectionType_IsHarmless()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository().UseEntityFrameworkCore<StoreDbContext>();

        // Act
        builder.UseDapper(_ => new SqliteConnection(_database.ConnectionString)).UseDapper(_ => new SqliteConnection(_database.ConnectionString));

        // Assert
        Assert.Single(builder.Services, static descriptor => descriptor.ServiceType == typeof(IDbSession));
    }

    [Fact]
    public void UseDapper_WithAnotherConnectionType_Throws()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository().UseDapper(_ => new SqliteConnection(_database.ConnectionString));

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => builder.UseDapper(_ => new ReplicaConnection(_database.ConnectionString)));
    }

    [Fact]
    public async Task UseDapper_Alone_ReadsOnTheSessionsConnection()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();

        // Act
        var readConnection = await session.GetOpenReadConnectionAsync(CancellationToken);

        // Assert
        Assert.Same(await session.GetOpenConnectionAsync(CancellationToken), readConnection);
        Assert.Equal(typeof(SqliteConnection), session.ContextType);
    }

    private sealed class ReplicaConnection(string connectionString) : SqliteConnection(connectionString);
}
