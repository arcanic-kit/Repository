namespace Arcanic.Repository.Abstractions;

/// <summary>
/// The repositories of the current scope, and the commit of the changes staged through them, all at once.
/// </summary>
/// <remarks>
/// An application service can depend on the unit of work alone: it gets the repositories it needs with
/// <see cref="GetRepository{TRepository}"/>, stages its changes through them, then calls <see cref="SaveChangesAsync"/>.
/// </remarks>
public interface IUnitOfWork
{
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
    /// Saves every change staged since the last save (added, changed and removed aggregates) in a single transaction.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task whose result is the number of rows written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
