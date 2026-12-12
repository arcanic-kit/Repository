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

// A session that only counts its saves and staged writes: the unit of work's contract, without a database.
public sealed class FakeSession : IDbSession
{
    private readonly List<Func<DbConnection, DbTransaction, CancellationToken, Task<int>>> _writes = [];

    public Type ContextType => typeof(FakeSession);

    public DbTransaction? CurrentTransaction => null;

    public int Saves { get; private set; }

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
}

public sealed class OtherSession : IDbSession
{
    public Type ContextType => typeof(OtherSession);

    public DbTransaction? CurrentTransaction => null;

    public ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write) => throw new NotSupportedException();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
