using System.Data.Common;
using Arcanic.Repository.Abstractions;

namespace Arcanic.Repository;

/// <summary>
/// The database session of a scope: the connection its repositories share, and the writes its unit of work saves.
/// </summary>
/// <remarks>
/// <para>
/// One session per scope, chosen at registration: <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> makes it the
/// <c>DbContext</c>, so a Dapper repository next to EF Core repositories runs on the context's connection and saves
/// with its changes; <c>UseDapper(connectionFactory)</c> alone makes it a connection of its own. Next to EF Core,
/// <c>UseDapper(connectionFactory)</c> gives the read repositories that connection instead
/// (<see cref="GetOpenReadConnectionAsync"/>). <see cref="IUnitOfWork.SaveChangesAsync"/> calls <see cref="SaveChangesAsync"/>, and
/// the unit of work's transaction methods call their namesakes here.
/// </para>
/// <para>
/// Implement it to plug in another data access technology, and register it with <c>UseDbSession&lt;TSession&gt;()</c>.
/// </para>
/// </remarks>
public interface IDbSession
{
    /// <summary>
    /// Gets the type that names the session in telemetry: the <c>DbContext</c> (<c>SaveChanges AppDbContext</c>), or the
    /// connection type (<c>SaveChanges SqliteConnection</c>).
    /// </summary>
    Type ContextType { get; }

    /// <summary>
    /// Gets the transaction the session's connection runs in, if one is open: commands on the connection must enlist in it.
    /// </summary>
    DbTransaction? CurrentTransaction { get; }

    /// <summary>
    /// Gets the session's connection, opened. The session owns it: don't close or dispose it.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The open connection.</returns>
    ValueTask<DbConnection> GetOpenConnectionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the transaction the read repositories' queries run in: <see cref="CurrentTransaction"/>, unless they have a
    /// connection of their own (<c>UseDapper(connectionFactory)</c> next to EF Core), which runs in none.
    /// </summary>
    DbTransaction? ReadTransaction => CurrentTransaction;

    /// <summary>
    /// Gets the connection the read repositories' queries run on, opened: <see cref="GetOpenConnectionAsync"/>, unless
    /// they have a connection of their own (<c>UseDapper(connectionFactory)</c> next to EF Core). The session owns it:
    /// don't close or dispose it.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The open connection.</returns>
    ValueTask<DbConnection> GetOpenReadConnectionAsync(CancellationToken cancellationToken = default) =>
        GetOpenConnectionAsync(cancellationToken);

    /// <summary>
    /// Stages a write, which <see cref="SaveChangesAsync"/> runs, after the writes staged before it, in the save's transaction.
    /// </summary>
    /// <param name="write">The write: runs its commands on the connection, in the transaction, and returns the number of rows written.</param>
    void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write);

    /// <summary>
    /// Saves every change staged since the last save in a single transaction: <see cref="CurrentTransaction"/>, which
    /// stays open, or else one of its own, which it commits.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task whose result is the number of rows written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a transaction on the session's connection, which becomes <see cref="CurrentTransaction"/> until
    /// <see cref="CommitTransactionAsync"/> or <see cref="RollbackTransactionAsync"/> ends it. If the scope ends first,
    /// the session disposes it, which rolls it back.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is open.</returns>
    /// <exception cref="InvalidOperationException"><see cref="CurrentTransaction"/> is already set.</exception>
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits <see cref="CurrentTransaction"/>, then disposes it. If the commit fails, it stays current, for
    /// <see cref="RollbackTransactionAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is committed.</returns>
    /// <exception cref="InvalidOperationException"><see cref="CurrentTransaction"/> is not set.</exception>
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back <see cref="CurrentTransaction"/>, disposes it, and discards the changes staged since the last save.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is rolled back.</returns>
    /// <exception cref="InvalidOperationException"><see cref="CurrentTransaction"/> is not set.</exception>
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
}
