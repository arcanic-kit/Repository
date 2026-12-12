using System.Diagnostics.CodeAnalysis;
using Arcanic.Repository.Diagnostics;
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
/// <see cref="GetByIdAsync"/>. With <c>AddTelemetry()</c> (package <c>Arcanic.Repository.OpenTelemetry</c>), every
/// asynchronous method of the repository, its own queries included, runs inside a span named after the method and the
/// repository (<c>List ProductReadRepository</c>) when it's called through one of its interfaces.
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
    public virtual Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        RepositoryTelemetry.ShouldTraceOperation(this)
            ? TraceGetByIdAsync(id, cancellationToken)
            : FindByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public virtual Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default) =>
        RepositoryTelemetry.ShouldTraceOperation(this)
            ? TraceExistsAsync(id, cancellationToken)
            : AnyByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        RepositoryTelemetry.ShouldTraceOperation(this)
            ? TraceCountAsync(cancellationToken)
            : Query.CountAsync(cancellationToken);

    // The traced paths are their own methods, so the closures are only allocated when telemetry listens. The tracing
    // proxy of Arcanic.Repository.OpenTelemetry traces calls through the interfaces itself: these then don't.
    private Task<TAggregate?> TraceGetByIdAsync(TId id, CancellationToken cancellationToken) =>
        TraceOperationAsync(nameof(GetByIdAsync), token => FindByIdAsync(id, token), cancellationToken);

    private Task<bool> TraceExistsAsync(TId id, CancellationToken cancellationToken) =>
        TraceOperationAsync(nameof(ExistsAsync), token => AnyByIdAsync(id, token), cancellationToken);

    private Task<int> TraceCountAsync(CancellationToken cancellationToken) =>
        TraceOperationAsync(nameof(CountAsync), token => Query.CountAsync(token), cancellationToken);

    private Task<TResult> TraceOperationAsync<TResult>(string method, Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken) =>
        RepositoryTelemetry.TraceOperationAsync(method, RepositoryKind.Read, GetType(), typeof(TAggregate), operation, cancellationToken);

    private Task<TAggregate?> FindByIdAsync(TId id, CancellationToken cancellationToken) =>
        Query.FirstOrDefaultAsync(aggregate => aggregate.Id.Equals(id), cancellationToken);

    private Task<bool> AnyByIdAsync(TId id, CancellationToken cancellationToken) =>
        Query.AnyAsync(aggregate => aggregate.Id.Equals(id), cancellationToken);
}
