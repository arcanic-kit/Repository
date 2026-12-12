using System.Diagnostics.CodeAnalysis;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IReadRepository{TAggregate, TId}"/>. Derive from it, implement
/// the aggregate's own read repository interface, and write its queries against <see cref="Query"/>.
/// </summary>
/// <remarks>
/// Every query starts from <see cref="Query"/>, which tracks nothing: the change tracker keeps no snapshot of what a
/// query only reads. Every member is virtual, so a read repository can, for example, include child collections in
/// <see cref="GetByIdAsync"/>. In a project that references <c>Arcanic.Repository.OpenTelemetry</c>, a source
/// generator wraps the repository's interfaces in a decorator that runs every asynchronous method, its own queries
/// included, inside a span named after the method and the repository (<c>List ProductReadRepository</c>).
/// </remarks>
/// <typeparam name="TDbContext">The context the repository reads through.</typeparam>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public abstract class EfCoreReadRepository<TDbContext, [DynamicallyAccessedMembers(EntityTypeMembers.Required)] TAggregate, TId>
    : IReadRepository<TAggregate, TId>
    where TDbContext : DbContext
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EfCoreReadRepository{TDbContext, TAggregate, TId}"/> class.
    /// </summary>
    /// <param name="dbContext">The context the repository reads through.</param>
    protected EfCoreReadRepository(TDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        DbContext = dbContext;
    }

    /// <summary>
    /// Gets the context the repository reads through.
    /// </summary>
    protected TDbContext DbContext { get; }

    /// <summary>
    /// Gets the aggregate roots, untracked: the start of every query of the repository.
    /// </summary>
    protected IQueryable<TAggregate> Query => DbContext.Set<TAggregate>().AsNoTracking();

    /// <inheritdoc />
    /// <remarks>Loads the root only, not its navigations: override it to include them.</remarks>
    public virtual async Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        await Query.FirstOrDefaultAsync(aggregate => aggregate.Id.Equals(id), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public virtual async Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default) =>
        await Query.AnyAsync(aggregate => aggregate.Id.Equals(id), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public virtual async Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        await Query.CountAsync(cancellationToken).ConfigureAwait(false);
}
