using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Tests.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

// An application on EF Core with Dapper repositories next to its EF Core ones: UseEntityFrameworkCore<StoreDbContext>().UseDapper().
public sealed class MixedWithEntityFrameworkCoreTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task DapperRepository_RunsOnTheDbContextsConnection()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();

        // Act
        var connection = await session.GetOpenConnectionAsync(CancellationToken);

        // Assert
        Assert.Same(dbContext.Database.GetDbConnection(), connection);
        Assert.Equal(typeof(StoreDbContext), session.ContextType);
    }

    [Fact]
    public async Task DapperReadRepository_AfterAnEntityFrameworkCoreSave_ReadsIt()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        scope.ServiceProvider.GetRequiredService<StoreDbContext>().Add(new Customer(1, "Ada"));
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Act
        var found = await unitOfWork.GetRepository<ICustomerReadRepository>().GetByIdAsync(1, CancellationToken);

        // Assert
        Assert.Equal("Ada", found?.Name);
    }

    [Fact]
    public async Task DapperReadRepository_InTheDbContextsTransaction_EnlistsInIt()
    {
        // Arrange: SQLite refuses a command on a connection with a pending transaction unless the command has it.
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(CancellationToken);
        dbContext.Add(new Customer(1, "Ada"));
        await dbContext.SaveChangesAsync(CancellationToken);

        // Act
        var names = await scope.ServiceProvider.GetRequiredService<ICustomerReadRepository>().ListNamesAsync(CancellationToken);

        // Assert: the uncommitted row, seen through the transaction.
        Assert.Equal(["Ada"], names);
    }

    [Fact]
    public async Task SaveChangesAsync_EntityFrameworkCoreChangesAndDapperWrites_CommitTogether()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Welcome"), CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);

        // Act
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(2, written);
        Assert.Equal(1, _database.Count("Note"));
        Assert.Equal(1, _database.Count("Customer"));
    }

    [Fact]
    public async Task SaveChangesAsync_ADapperWriteFails_RollsBackTheEntityFrameworkCoreChangesToo()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (9, 'Taken')");
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Welcome"), CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(2, "Taken"), CancellationToken);

        // Act
        await Assert.ThrowsAsync<SqliteException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        Assert.Equal(0, _database.Count("Note"));
        Assert.Equal(1, _database.Count("Customer"));
    }

    [Fact]
    public async Task SaveChangesAsync_InTheCallersTransaction_LeavesTheCommitToIt()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);

        // Act
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await transaction.RollbackAsync(CancellationToken);

        // Assert
        Assert.Equal(0, _database.Count("Customer"));
    }

    [Fact]
    public async Task CommitTransactionAsync_EntityFrameworkCoreChangesAndDapperWritesOverTwoSaves_CommitsThemAll()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Welcome"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Act
        await unitOfWork.CommitTransactionAsync(CancellationToken);

        // Assert
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(1, _database.Count("Note"));
        Assert.Equal(1, _database.Count("Customer"));
    }

    [Fact]
    public async Task RollbackTransactionAsync_AfterSavingEntityFrameworkCoreChangesAndDapperWrites_UndoesThemAll()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await unitOfWork.GetRepository<INoteRepository>().AddAsync(new Note(1, "Welcome"), CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Act
        await unitOfWork.RollbackTransactionAsync(CancellationToken);

        // Assert
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(0, _database.Count("Note"));
        Assert.Equal(0, _database.Count("Customer"));
        Assert.Empty(scope.ServiceProvider.GetRequiredService<StoreDbContext>().ChangeTracker.Entries());
    }

    [Fact]
    public async Task BeginTransactionAsync_DapperReadRepositoryOnTheDbContextsConnection_ReadsTheUncommittedRows()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Act
        var names = await unitOfWork.GetRepository<ICustomerReadRepository>().ListNamesAsync(CancellationToken);

        // Assert
        Assert.Equal(["Ada"], names);
    }
}
