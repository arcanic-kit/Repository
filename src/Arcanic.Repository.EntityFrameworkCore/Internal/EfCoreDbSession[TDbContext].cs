using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// The <see cref="IDbSession"/> of a <typeparamref name="TDbContext"/>: other repositories (Dapper's) share the context's
/// connection and transaction, and their staged writes are saved with the context's changes, in one transaction.
/// </summary>
/// <typeparam name="TDbContext">The context of the scope.</typeparam>
/// <param name="dbContext">The context of the current scope.</param>
internal sealed class EfCoreDbSession<TDbContext>(TDbContext dbContext) : IDbSession
    where TDbContext : DbContext
{
    private readonly List<Func<DbConnection, DbTransaction, CancellationToken, Task<int>>> _writes = [];

    /// <inheritdoc />
    public Type ContextType => typeof(TDbContext);

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction => dbContext.Database.CurrentTransaction?.GetDbTransaction();

    /// <inheritdoc />
    /// <remarks>Opened through the context, which closes it when it's disposed.</remarks>
    public async ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        return dbContext.Database.GetDbConnection();
    }

    /// <inheritdoc />
    public void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        _writes.Add(write);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Saves the context's changes first, then runs the staged writes in the order they were staged, all in the context's
    /// current transaction or, when there is none, in one this save begins and commits. Without staged writes, it's
    /// <see cref="DbContext.SaveChangesAsync(CancellationToken)"/>.
    /// </remarks>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _writes.Count == 0
            ? dbContext.SaveChangesAsync(cancellationToken)
            : SaveWithStagedWritesAsync(cancellationToken);

    /// <inheritdoc />
    /// <remarks>The context's transaction: <c>Database.CurrentTransaction</c>, disposed with the context.</remarks>
    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already open in this scope. Commit it (IUnitOfWork.CommitTransactionAsync) or roll it back (IUnitOfWork.RollbackTransactionAsync) before beginning another.");
        }

        await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>Commits the context's current transaction, whoever began it.</remarks>
    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = CurrentContextTransaction();

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await transaction.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Rolls back the context's current transaction, whoever began it, then clears the change tracker: the entries it
    /// saved in the transaction would otherwise claim rows that no longer exist.
    /// </remarks>
    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = CurrentContextTransaction();

        try
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
            _writes.Clear();
            dbContext.ChangeTracker.Clear();
        }
    }

    private IDbContextTransaction CurrentContextTransaction() =>
        dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                "No transaction is open in this scope. Begin one with IUnitOfWork.BeginTransactionAsync first.");

    private async Task<int> SaveWithStagedWritesAsync(CancellationToken cancellationToken)
    {
        var writes = _writes.ToArray();

        // Staged writes run once, whether the save succeeds or not.
        _writes.Clear();

        var connection = await GetOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ownTransaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        try
        {
            var written = await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var transaction = dbContext.Database.CurrentTransaction!.GetDbTransaction();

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
            // Rolls back when the commit wasn't reached.
            if (ownTransaction is not null)
            {
                await ownTransaction.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
