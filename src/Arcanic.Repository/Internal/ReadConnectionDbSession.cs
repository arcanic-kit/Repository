using System.Data;
using System.Data.Common;

namespace Arcanic.Repository.Internal;

/// <summary>
/// The session of a scope whose read repositories have a connection of their own: everything goes to the session but
/// the reads, which run on that connection, created on first use and disposed with the scope, outside any transaction.
/// </summary>
/// <param name="session">The session the unit of work saves through.</param>
/// <param name="connectionFactory">Creates the read connection.</param>
internal sealed class ReadConnectionDbSession(IDbSession session, Func<DbConnection> connectionFactory)
    : IDbSession, IAsyncDisposable, IDisposable
{
    private DbConnection? _connection;

    public Type ContextType => session.ContextType;

    public DbTransaction? CurrentTransaction => session.CurrentTransaction;

    public DbTransaction? ReadTransaction => null;

    public ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default) =>
        session.GetOpenConnectionAsync(cancellationToken);

    public async ValueTask<DbConnection> GetOpenReadConnectionAsync(CancellationToken cancellationToken = default)
    {
        _connection ??= connectionFactory()
            ?? throw new InvalidOperationException("The connection factory given to UseDapper returned null.");

        if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        return _connection;
    }

    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write) => session.Stage(write);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => session.SaveChangesAsync(cancellationToken);

    // The reads stay outside the transaction, on their own connection.
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => session.BeginTransactionAsync(cancellationToken);

    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => session.CommitTransactionAsync(cancellationToken);

    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => session.RollbackTransactionAsync(cancellationToken);

    // The session itself belongs to the container, which disposes it.
    public ValueTask DisposeAsync() => _connection?.DisposeAsync() ?? ValueTask.CompletedTask;

    public void Dispose() => _connection?.Dispose();
}
