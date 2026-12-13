using System.Data;
using System.Data.Common;

namespace Arcanic.Repository.Dapper.Internal;

/// <summary>
/// The <see cref="IDbSession"/> of a Dapper-only application: a connection of its own, created on first use and
/// disposed with the scope, and a transaction for each save, unless the unit of work opened one.
/// </summary>
/// <typeparam name="TConnection">The connection type.</typeparam>
/// <param name="services">The services of the current scope, given to <paramref name="connectionFactory"/>.</param>
/// <param name="connectionFactory">Creates the connection of the scope.</param>
internal sealed class DapperDbSession<TConnection>(IServiceProvider services, Func<IServiceProvider, TConnection> connectionFactory)
    : IDbSession, IAsyncDisposable, IDisposable
    where TConnection : DbConnection
{
    private readonly List<Func<DbConnection, DbTransaction, CancellationToken, Task<int>>> _writes = [];
    private TConnection? _connection;
    private bool _disposed;

    /// <inheritdoc />
    public Type ContextType => typeof(TConnection);

    /// <inheritdoc />
    /// <remarks>
    /// Open from <see cref="BeginTransactionAsync"/> to <see cref="CommitTransactionAsync"/> or
    /// <see cref="RollbackTransactionAsync"/>, and otherwise only while <see cref="SaveChangesAsync"/> runs the staged writes.
    /// </remarks>
    public DbTransaction? CurrentTransaction { get; private set; }

    /// <inheritdoc />
    public async ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _connection ??= connectionFactory(services)
            ?? throw new InvalidOperationException($"The connection factory given to UseDapper returned null instead of a {typeof(TConnection).Name}.");

        if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        return _connection;
    }

    /// <inheritdoc />
    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        _writes.Add(write);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Runs the staged writes, in the order they were staged, in <see cref="CurrentTransaction"/> or, when there is none,
    /// in one this save begins and commits. Nothing staged, nothing to do.
    /// </remarks>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _writes.Count == 0 ? Task.FromResult(0) : SaveStagedWritesAsync(cancellationToken);

    /// <inheritdoc />
    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already open in this scope. Commit it (IUnitOfWork.CommitTransactionAsync) or roll it back (IUnitOfWork.RollbackTransactionAsync) before beginning another.");
        }

        var connection = await GetOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        CurrentTransaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = CurrentTransactionOrThrow();

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        CurrentTransaction = null;
        await transaction.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = CurrentTransactionOrThrow();

        try
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CurrentTransaction = null;
            _writes.Clear();
            await transaction.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>Rolls back a transaction still open.</remarks>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;

        if (CurrentTransaction is not null)
        {
            await CurrentTransaction.DisposeAsync().ConfigureAwait(false);
            CurrentTransaction = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>Rolls back a transaction still open.</remarks>
    public void Dispose()
    {
        _disposed = true;
        CurrentTransaction?.Dispose();
        CurrentTransaction = null;
        _connection?.Dispose();
    }

    private DbTransaction CurrentTransactionOrThrow() =>
        CurrentTransaction
            ?? throw new InvalidOperationException(
                "No transaction is open in this scope. Begin one with IUnitOfWork.BeginTransactionAsync first.");

    private async Task<int> SaveStagedWritesAsync(CancellationToken cancellationToken)
    {
        var writes = _writes.ToArray();

        // Staged writes run once, whether the save succeeds or not.
        _writes.Clear();

        var connection = await GetOpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        // In the open transaction, if there is one: it's its opener's to commit.
        var ownTransaction = CurrentTransaction is null
            ? await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var transaction = ownTransaction ?? CurrentTransaction!;
        CurrentTransaction = transaction;

        try
        {
            var written = 0;

            foreach (var write in writes)
            {
                written += await write(connection, transaction, cancellationToken).ConfigureAwait(false);
            }

            if (ownTransaction is not null)
            {
                await ownTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return written;
        }
        finally
        {
            if (ownTransaction is not null)
            {
                CurrentTransaction = null;

                // Rolls back when the commit wasn't reached.
                await ownTransaction.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
