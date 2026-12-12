namespace Arcanic.Repository.Abstractions;

/// <summary>
/// The root of an aggregate: the only entity of the aggregate loaded and saved through a repository. The entities it
/// holds change only through it.
/// </summary>
/// <typeparam name="TId">The type of the identity.</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AggregateRoot{TId}"/> class without an identity, for an ORM that sets
    /// the identity when it loads the root.
    /// </summary>
    protected AggregateRoot()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AggregateRoot{TId}"/> class with its identity.
    /// </summary>
    /// <param name="id">The root's identity.</param>
    protected AggregateRoot(TId id) : base(id)
    {
    }
}
