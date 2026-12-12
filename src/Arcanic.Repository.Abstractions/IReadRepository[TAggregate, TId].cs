namespace Arcanic.Repository.Abstractions;

/// <summary>
/// Reads one kind of aggregate root, for queries: what it returns is untracked, so changing it saves nothing.
/// </summary>
/// <remarks>
/// The read side of an aggregate. To change a root, load it through its <see cref="IRepository{TAggregate, TId}"/>
/// instead, which tracks it. Extend this interface with the queries an aggregate needs
/// (for example <c>IProductReadRepository : IReadRepository&lt;Product, Guid&gt;</c>).
/// </remarks>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public interface IReadRepository<TAggregate, in TId> : IRepository
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Gets the root with this identity, untracked, or <see langword="null"/> when there's none.
    /// </summary>
    /// <param name="id">The root's identity.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The untracked root, or <see langword="null"/>.</returns>
    Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether a root with this identity exists, without loading it.
    /// </summary>
    /// <param name="id">The root's identity.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it exists; otherwise <see langword="false"/>.</returns>
    Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the roots.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The number of roots.</returns>
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
