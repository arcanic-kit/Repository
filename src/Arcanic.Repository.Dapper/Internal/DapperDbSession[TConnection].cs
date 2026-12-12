using System.Data;
using System.Data.Common;

namespace Arcanic.Repository.Dapper.Internal;

/// <summary>
/// The <see cref="IDbSession"/> of a Dapper-only application: a connection of its own, created on first use and
/// disposed with the scope, and a transaction for each save.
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
    /// <remarks>Open only while <see cref="SaveChangesAsync"/> runs the staged writes.</remarks>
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
    /// <remarks>Runs the staged writes, in the order they were staged, in one transaction. Nothing staged, nothing to do.</remarks>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _writes.Count == 0 ? Task.FromResult(0) : SaveStagedWritesAsync(cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _disposed = true;

        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        _connection?.Dispose();
    }

    private async Task<int> SaveStagedWritesAsync(CancellationToken cancellationToken)
    {
        var writes = _writes.ToArray();

        // Staged writes run once, whether the save succeeds or not.
        _writes.Clear();

        var connection = await GetOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        CurrentTransaction = transaction;

        try
        {
            var written = 0;

            foreach (var write in writes)
            {
                written += await write(connection, transaction, cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return written;
        }
        finally
        {
            CurrentTransaction = null;

            // Rolls back when the commit wasn't reached.
            await transaction.DisposeAsync().ConfigureAwait(false);
        }
    }
}
