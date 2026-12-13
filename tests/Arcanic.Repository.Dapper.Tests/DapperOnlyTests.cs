using System.Data;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Tests.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

// An application on Dapper alone: AddArcanicRepository().UseDapper(...).
public sealed class DapperOnlyTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task ReadRepository_BuiltInReads_ReadTheAggregateTable()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Ada'), (2, 'Grace')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var customerReadRepository = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<ICustomerReadRepository>();

        // Act
        var found = await customerReadRepository.GetByIdAsync(2, CancellationToken);
        var missing = await customerReadRepository.GetByIdAsync(3, CancellationToken);
        var exists = await customerReadRepository.ExistsAsync(1, CancellationToken);
        var existsMissing = await customerReadRepository.ExistsAsync(3, CancellationToken);
        var count = await customerReadRepository.CountAsync(CancellationToken);

        // Assert
        Assert.NotNull(found);
        Assert.Equal(2, found.Id);
        Assert.Equal("Grace", found.Name);
        Assert.Null(missing);
        Assert.True(exists);
        Assert.False(existsMissing);
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task ReadRepository_OwnQuery_UsesTheHelpers()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Grace'), (2, 'Ada')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var customerReadRepository = scope.ServiceProvider.GetRequiredService<ICustomerReadRepository>();

        // Act
        var names = await customerReadRepository.ListNamesAsync(CancellationToken);

        // Assert
        Assert.Equal(["Ada", "Grace"], names);
    }

    [Fact]
    public async Task AddAsync_BeforeTheSave_WritesNothing()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();

        // Act
        await customerRepository.AddAsync(new Customer(1, "Ada"), CancellationToken);
        var countBeforeSave = _database.Count("Customer");
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(0, countBeforeSave);
        Assert.Equal(1, written);
        Assert.Equal(1, _database.Count("Customer", "Id = 1 AND Name = 'Ada'"));
    }

    [Fact]
    public async Task SaveChangesAsync_StagedWrites_RunInOrderInOneTransaction()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (9, 'Old')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();
        var customer = new Customer(1, "Ada");
        var old = await customerRepository.GetByIdAsync(9, CancellationToken);

        // Act: an insert, then an update of the same row, then a delete.
        await customerRepository.AddAsync(customer, CancellationToken);
        customer.Rename("Ada Lovelace");
        customerRepository.Update(customer);
        customerRepository.Remove(old!);
        var written = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(3, written);
        Assert.Equal(1, _database.Count("Customer"));
        Assert.Equal(1, _database.Count("Customer", "Id = 1 AND Name = 'Ada Lovelace'"));
    }

    [Fact]
    public async Task SaveChangesAsync_AWriteFails_RollsBackEveryStagedWrite()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (9, 'Taken')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();
        await customerRepository.AddAsync(new Customer(1, "Ada"), CancellationToken);
        await customerRepository.AddAsync(new Customer(2, "Taken"), CancellationToken);

        // Act
        await Assert.ThrowsAsync<SqliteException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        Assert.Equal(1, _database.Count("Customer"));
        Assert.Equal(0, await unitOfWork.SaveChangesAsync(CancellationToken));
    }

    [Fact]
    public async Task CommitTransactionAsync_TwoSaves_CommitsBoth()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await customerRepository.AddAsync(new Customer(1, "Ada"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await customerRepository.AddAsync(new Customer(2, "Grace"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        var activeBeforeCommit = unitOfWork.HasActiveTransaction;

        // Act
        await unitOfWork.CommitTransactionAsync(CancellationToken);

        // Assert
        Assert.True(activeBeforeCommit);
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(2, _database.Count("Customer"));
    }

    [Fact]
    public async Task RollbackTransactionAsync_AfterASave_UndoesItAndDiscardsWhatIsStaged()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);
        await customerRepository.AddAsync(new Customer(1, "Ada"), CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        await customerRepository.AddAsync(new Customer(2, "Grace"), CancellationToken);

        // Act
        await unitOfWork.RollbackTransactionAsync(CancellationToken);
        var writtenAfterRollback = await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.Equal(0, writtenAfterRollback);
        Assert.Equal(0, _database.Count("Customer"));
    }

    [Fact]
    public async Task BeginTransactionAsync_ReadRepository_ReadsTheUncommittedRows()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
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

    [Fact]
    public async Task Scope_DisposedWithTheTransactionOpen_RollsItBack()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();

        // Act
        await using (var scope = provider.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginTransactionAsync(CancellationToken);
            await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
            await unitOfWork.SaveChangesAsync(CancellationToken);
        }

        // Assert
        Assert.Equal(0, _database.Count("Customer"));
    }

    [Fact]
    public async Task BeginTransactionAsync_TransactionAlreadyOpen_ThrowsNamingTheFix()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginTransactionAsync(CancellationToken));

        // Assert
        Assert.Contains("CommitTransactionAsync", exception.Message, StringComparison.Ordinal);
        Assert.True(unitOfWork.HasActiveTransaction);
    }

    [Fact]
    public async Task CommitAndRollback_NoTransactionOpen_ThrowNamingTheFix()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        var commit = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.CommitTransactionAsync(CancellationToken));
        var rollback = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.RollbackTransactionAsync(CancellationToken));

        // Assert
        Assert.Contains("BeginTransactionAsync", commit.Message, StringComparison.Ordinal);
        Assert.Contains("BeginTransactionAsync", rollback.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scope_DisposedWithoutASave_WritesNothing()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();

        // Act
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
        }

        // Assert
        Assert.Equal(0, _database.Count("Customer"));
    }

    [Fact]
    public async Task SaveChangesAsync_NothingStaged_WritesNothing()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var written = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken);

        // Assert
        Assert.Equal(0, written);
    }

    [Fact]
    public async Task Session_ScopeDisposed_ClosesItsConnection()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var connection = await session.GetOpenConnectionAsync(CancellationToken);

        // Act
        await scope.DisposeAsync();

        // Assert
        Assert.IsType<SqliteConnection>(connection);
        Assert.Equal(typeof(SqliteConnection), session.ContextType);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task ReadRepository_WithAConnectionOfItsOwn_ReadsThroughIt()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Ada')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var replicaCustomerReadRepository = scope.ServiceProvider.GetRequiredService<IReplicaCustomerReadRepository>();
        var replica = scope.ServiceProvider.GetRequiredKeyedService<SqliteConnection>(SqliteDatabase.ReplicaKey);

        // Act
        var found = await replicaCustomerReadRepository.GetByIdAsync(1, CancellationToken);

        // Assert
        Assert.Equal("Ada", found?.Name);
        Assert.Equal(ConnectionState.Open, replica.State);
    }
}
