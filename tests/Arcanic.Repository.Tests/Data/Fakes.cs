using System.Data;
using System.Data.Common;
using Arcanic.Repository.Abstractions;

namespace Arcanic.Repository.Tests.Data;

public sealed class Thing(int id) : AggregateRoot<int>(id);

public interface IThingReadRepository : IReadRepository<Thing, int>;

// A hand-written read repository: the core registers any class that implements a repository interface.
public sealed class ThingReadRepository : IThingReadRepository
{
    public Task<Thing?> GetByIdAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<Thing?>(new Thing(id));

    public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
}

// A session that only records its saves, staged writes and transaction calls: the unit of work's contract, without a database.
public sealed class FakeSession : IDbSession
{
    private readonly List<Func<DbConnection, DbTransaction, CancellationToken, Task<int>>> _writes = [];

    public Type ContextType => typeof(FakeSession);

    public DbTransaction? CurrentTransaction { get; private set; }

    public int Saves { get; private set; }

    public List<string> TransactionCalls { get; } = [];

    public Exception? FailWith { get; set; }

    public ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write) => _writes.Add(write);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;

        if (FailWith is not null)
        {
            return Task.FromException<int>(FailWith);
        }

        var written = _writes.Count;
        _writes.Clear();
        return Task.FromResult(written);
    }

    public Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        TransactionCalls.Add("Begin");
        CurrentTransaction = new FakeTransaction();
        return Task.CompletedTask;
    }

    public Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        TransactionCalls.Add("Commit");
        CurrentTransaction = null;
        return Task.CompletedTask;
    }

    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        TransactionCalls.Add("Rollback");
        CurrentTransaction = null;
        _writes.Clear();
        return Task.CompletedTask;
    }

    private sealed class FakeTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.Unspecified;

        protected override DbConnection? DbConnection => null;

        public override void Commit()
        {
        }

        public override void Rollback()
        {
        }
    }
}

public sealed class OtherSession : IDbSession
{
    public Type ContextType => typeof(OtherSession);

    public DbTransaction? CurrentTransaction => null;

    public ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write) => throw new NotSupportedException();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
