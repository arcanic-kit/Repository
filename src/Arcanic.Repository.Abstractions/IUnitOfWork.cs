namespace Arcanic.Repository.Abstractions;

/// <summary>
/// The repositories of the current scope, and the commit of the changes staged through them, all at once.
/// </summary>
/// <remarks>
/// <para>
/// An application service can depend on the unit of work alone: it gets the repositories it needs with
/// <see cref="GetRepository{TRepository}"/>, stages its changes through them, then calls <see cref="SaveChangesAsync"/>.
/// </para>
/// <para>
/// Each save runs in a transaction of its own. To make several saves one, or to keep a save from committing until
/// later, open a transaction with <see cref="BeginTransactionAsync"/>: the saves then run in it, and nothing they write
/// is committed until <see cref="CommitTransactionAsync"/>. <see cref="RollbackTransactionAsync"/> discards it, and a
/// scope that ends with the transaction still open rolls it back.
/// </para>
/// </remarks>
public interface IUnitOfWork
{
    /// <summary>
    /// Gets a value indicating whether a transaction is open in the current scope, begun by
    /// <see cref="BeginTransactionAsync"/> or directly on the database session (such as the <c>DbContext</c>'s).
    /// </summary>
    bool HasActiveTransaction { get; }

    /// <summary>
    /// Gets a repository of the current scope, whose changes this unit of work saves.
    /// </summary>
    /// <typeparam name="TRepository">
    /// The repository interface: a write repository, such as <c>IProductRepository</c> or <c>IRepository&lt;Product, Guid&gt;</c>,
    /// or a read repository, such as <c>IProductReadRepository</c> or <c>IReadRepository&lt;Product, Guid&gt;</c>.
    /// </typeparam>
    /// <returns>The repository.</returns>
    /// <exception cref="InvalidOperationException">No repository is registered for <typeparamref name="TRepository"/>.</exception>
    TRepository GetRepository<TRepository>()
        where TRepository : class, IRepository;

    /// <summary>
    /// Saves every change staged since the last save (added, changed and removed aggregates) in a single transaction:
    /// the one <see cref="BeginTransactionAsync"/> opened, which stays open, or else one of its own, which it commits.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task whose result is the number of rows written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a transaction that the following saves, and the queries that share the session's connection, run in, until
    /// <see cref="CommitTransactionAsync"/> or <see cref="RollbackTransactionAsync"/> ends it.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is open.</returns>
    /// <exception cref="InvalidOperationException">A transaction is already open in the current scope.</exception>
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the transaction <see cref="BeginTransactionAsync"/> opened: everything saved since is written for good.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is committed.</returns>
    /// <remarks>
    /// Only what was saved is committed: call <see cref="SaveChangesAsync"/> first. If the commit fails, the transaction
    /// stays open, for <see cref="RollbackTransactionAsync"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">No transaction is open in the current scope.</exception>
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the transaction <see cref="BeginTransactionAsync"/> opened: everything saved since is undone, and the
    /// changes staged since the last save are discarded.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the transaction is rolled back.</returns>
    /// <remarks>
    /// Aggregates read before the rollback are no longer tracked: read them again to change them.
    /// </remarks>
    /// <exception cref="InvalidOperationException">No transaction is open in the current scope.</exception>
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
}
