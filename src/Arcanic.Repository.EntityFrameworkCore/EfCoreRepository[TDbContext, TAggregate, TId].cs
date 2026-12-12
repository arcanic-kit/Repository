using System.Diagnostics.CodeAnalysis;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Arcanic.Repository;

/// <summary>
/// The Entity Framework Core implementation of <see cref="IRepository{TAggregate, TId}"/>, the write side of an aggregate.
/// Derive from it, implement the aggregate's own repository interface, and write its queries against <see cref="DbContext"/>
/// or <see cref="Set"/>. The read side derives from <see cref="EfCoreReadRepository{TDbContext, TAggregate, TId}"/>.
/// </summary>
/// <remarks>
/// The repository only stages changes in the change tracker of <typeparamref name="TDbContext"/>; the
/// <see cref="IUnitOfWork"/> registered by <c>AddArcanicRepository&lt;TDbContext&gt;</c> saves them. Every member is
/// virtual, so a repository can, for example, include child collections in <see cref="GetByIdAsync"/> or reconcile
/// them in <see cref="Update"/>. With <c>AddTelemetry()</c> (package <c>Arcanic.Repository.OpenTelemetry</c>), every
/// asynchronous method of the repository but <see cref="AddAsync"/>, its own queries included, runs inside a span named
/// after the method and the repository (<c>GetWithReviews ProductRepository</c>) when it's called through one of its
/// interfaces.
/// </remarks>
/// <typeparam name="TDbContext">The context the repository reads and stages changes through.</typeparam>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public abstract class EfCoreRepository<TDbContext, [DynamicallyAccessedMembers(EntityTypeMembers.Required)] TAggregate, TId>
    : IRepository<TAggregate, TId>
    where TDbContext : DbContext
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EfCoreRepository{TDbContext, TAggregate, TId}"/> class.
    /// </summary>
    /// <param name="dbContext">The context the repository reads and stages changes through.</param>
    protected EfCoreRepository(TDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        DbContext = dbContext;
    }

    /// <summary>
    /// Gets the context the repository reads and stages changes through.
    /// </summary>
    protected TDbContext DbContext { get; }

    /// <summary>
    /// Gets the set of the aggregate roots.
    /// </summary>
    protected DbSet<TAggregate> Set => DbContext.Set<TAggregate>();

    /// <inheritdoc />
    /// <remarks>Loads the root only, not its navigations: override it to include them.</remarks>
    public virtual Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        RepositoryTelemetry.ShouldTraceOperation(this)
            ? TraceGetByIdAsync(id, cancellationToken)
            : FindByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public virtual async Task AddAsync(TAggregate aggregate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        await Set.AddAsync(aggregate, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// For a tracked root, every entity of the aggregate that isn't tracked yet (one added to a collection, at any depth)
    /// is staged as new, and SaveChanges picks up the changes to the entities already tracked. For a detached root, the
    /// whole graph is attached as modified: new entities with a generated key that's already set are then taken for
    /// existing rows, so load the root tracked when entities are added to it.
    /// </remarks>
    public virtual void Update(TAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        // EF Core decides Added-vs-Modified for an untracked entity it finds in a tracked graph (in DetectChanges, or
        // in DbSet.Update) from whether its key looks set: a new child whose Guid key the domain generated is taken
        // for an existing row, and SaveChanges sends an UPDATE for a row that was never inserted. So new entities are
        // found and added here, before SaveChanges looks. Change detection is off meanwhile: Entry() would otherwise
        // run it first, attach those children as Modified, and none of them would still look new.
        var changeTracker = DbContext.ChangeTracker;
        var autoDetectChanges = changeTracker.AutoDetectChangesEnabled;
        changeTracker.AutoDetectChangesEnabled = false;

        try
        {
            var entry = DbContext.Entry(aggregate);

            if (entry.State == EntityState.Detached)
            {
                Set.Update(aggregate);
            }
            else
            {
                AddNewEntities(entry, new HashSet<object>(ReferenceEqualityComparer.Instance));
            }
        }
        finally
        {
            changeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        }
    }

    /// <inheritdoc />
    public virtual void Remove(TAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        Set.Remove(aggregate);
    }

    // The traced path is its own method, so the closure is only allocated when telemetry listens. The tracing proxy of
    // Arcanic.Repository.OpenTelemetry traces calls through the interfaces itself: this one then doesn't.
    private Task<TAggregate?> TraceGetByIdAsync(TId id, CancellationToken cancellationToken) =>
        RepositoryTelemetry.TraceOperationAsync(
            nameof(GetByIdAsync),
            RepositoryKind.Write,
            GetType(),
            typeof(TAggregate),
            token => FindByIdAsync(id, token),
            cancellationToken);

    private Task<TAggregate?> FindByIdAsync(TId id, CancellationToken cancellationToken) =>
        Set.FindAsync([id], cancellationToken).AsTask();

    // Walks the navigations from principal to dependent only, the entities the aggregate holds: never back to a
    // principal, nor across a many-to-many skip navigation to another aggregate. Owned entities are left to EF Core,
    // which tracks them through their owner. An untracked entity is added with its own graph; a tracked one is walked.
    private void AddNewEntities(EntityEntry entry, HashSet<object> visited)
    {
        if (!visited.Add(entry.Entity))
        {
            return;
        }

        foreach (var navigation in entry.Navigations)
        {
            if (navigation.Metadata is not INavigation { IsOnDependent: false } metadata || metadata.TargetEntityType.IsOwned())
            {
                continue;
            }

            foreach (var child in CurrentEntities(navigation))
            {
                var childEntry = DbContext.Entry(child);

                if (childEntry.State == EntityState.Detached)
                {
                    DbContext.Add(child);
                }
                else
                {
                    AddNewEntities(childEntry, visited);
                }
            }
        }
    }

    private static List<object> CurrentEntities(NavigationEntry navigation) =>
        navigation switch
        {
            CollectionEntry collection => collection.CurrentValue?.Cast<object>().ToList() ?? [],
            ReferenceEntry { CurrentValue: { } reference } => [reference],
            _ => [],
        };
}
