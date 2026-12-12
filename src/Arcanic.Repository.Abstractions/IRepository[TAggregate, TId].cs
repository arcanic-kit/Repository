namespace Arcanic.Repository;

/// <summary>
/// Loads and stages changes to one kind of aggregate root; only roots have a repository.
/// </summary>
/// <remarks>
/// A repository never saves: <see cref="AddAsync"/>, <see cref="Update"/> and <see cref="Remove"/> only stage the change,
/// and <see cref="IUnitOfWork.SaveChangesAsync"/> commits every staged change at once, so one operation can change
/// several aggregates in a single transaction. Extend this interface with the queries an aggregate needs
/// (for example <c>IProductRepository : IRepository&lt;Product, Guid&gt;</c>).
/// </remarks>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public interface IRepository<TAggregate, in TId> : IRepository
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Gets the root with this identity, tracked so changes made to it are saved, or <see langword="null"/> when there's none.
    /// </summary>
    /// <param name="id">The root's identity.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The tracked root, or <see langword="null"/>.</returns>
    Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the root with this identity, untracked, for a caller that only reads it, or <see langword="null"/> when there's none.
    /// </summary>
    /// <param name="id">The root's identity.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The untracked root, or <see langword="null"/>.</returns>
    Task<TAggregate?> GetByIdUntrackedAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new root, with the entities it holds, to be inserted by the next <see cref="IUnitOfWork.SaveChangesAsync"/>.
    /// </summary>
    /// <param name="aggregate">The new root.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that completes when the root is staged.</returns>
    Task AddAsync(TAggregate aggregate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages the changes made to a root, to be saved by the next <see cref="IUnitOfWork.SaveChangesAsync"/>.
    /// </summary>
    /// <remarks>
    /// Call it after changing a root. For a root loaded with <see cref="GetByIdAsync"/>, which is tracked, it stages the
    /// entities newly added to the aggregate as new ones. For a root that isn't tracked, such as one loaded with
    /// <see cref="GetByIdUntrackedAsync"/>, it attaches the root as changed.
    /// </remarks>
    /// <param name="aggregate">The changed root.</param>
    void Update(TAggregate aggregate);

    /// <summary>
    /// Stages the removal of a root, with the entities it holds, to be deleted by the next <see cref="IUnitOfWork.SaveChangesAsync"/>.
    /// </summary>
    /// <param name="aggregate">The root to remove.</param>
    void Remove(TAggregate aggregate);
}
