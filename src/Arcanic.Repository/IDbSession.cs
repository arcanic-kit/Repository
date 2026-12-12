using System.Data.Common;

namespace Arcanic.Repository;

/// <summary>
/// The database session of a scope: the connection its repositories share, and the writes its unit of work saves.
/// </summary>
/// <remarks>
/// <para>
/// One session per scope, chosen at registration: <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> makes it the
/// <c>DbContext</c>, so a Dapper repository next to EF Core repositories runs on the context's connection and saves
/// with its changes; <c>UseDapper(...)</c> makes it a connection of its own. <see cref="IUnitOfWork.SaveChangesAsync"/>
/// calls <see cref="SaveChangesAsync"/>.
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
    /// Stages a write, which <see cref="SaveChangesAsync"/> runs, after the writes staged before it, in the save's transaction.
    /// </summary>
    /// <param name="write">The write: runs its commands on the connection, in the transaction, and returns the number of rows written.</param>
    void Stage(Func<DbConnection, DbTransaction, CancellationToken, Task<int>> write);

    /// <summary>
    /// Saves every change staged since the last save in a single transaction.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task whose result is the number of rows written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
