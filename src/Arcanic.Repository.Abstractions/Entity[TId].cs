namespace Arcanic.Repository.Abstractions;

/// <summary>
/// An object with an identity: two entities are the same when they're of the same type and have the same <see cref="Id"/>.
/// </summary>
/// <typeparam name="TId">The type of the identity.</typeparam>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Entity{TId}"/> class without an identity, for an ORM that sets
    /// <see cref="Id"/> when it loads the entity.
    /// </summary>
    protected Entity()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Entity{TId}"/> class with its identity.
    /// </summary>
    /// <param name="id">The entity's identity.</param>
    protected Entity(TId id)
    {
        Id = id;
    }

    /// <summary>
    /// Gets the entity's identity, set once when it's created.
    /// </summary>
    public TId Id { get; protected init; } = default!;

    /// <summary>
    /// Determines whether <paramref name="left"/> and <paramref name="right"/> are the same entity, or both <see langword="null"/>.
    /// </summary>
    /// <param name="left">The first entity.</param>
    /// <param name="right">The second entity.</param>
    /// <returns><see langword="true"/> when they're the same entity; otherwise <see langword="false"/>.</returns>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) => Equals(left, right);

    /// <summary>
    /// Determines whether <paramref name="left"/> and <paramref name="right"/> are different entities.
    /// </summary>
    /// <param name="left">The first entity.</param>
    /// <param name="right">The second entity.</param>
    /// <returns><see langword="true"/> when they're different entities; otherwise <see langword="false"/>.</returns>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !Equals(left, right);

    /// <summary>
    /// Determines whether <paramref name="other"/> is the same type of entity with the same identity.
    /// </summary>
    /// <param name="other">The entity to compare with.</param>
    /// <returns><see langword="true"/> when it's the same entity; otherwise <see langword="false"/>.</returns>
    public bool Equals(Entity<TId>? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return GetType() == other.GetType() && Id.Equals(other.Id);
    }

    /// <summary>
    /// Determines whether <paramref name="obj"/> is the same type of entity with the same identity.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when it's the same entity; otherwise <see langword="false"/>.</returns>
    public override bool Equals(object? obj) => Equals(obj as Entity<TId>);

    /// <summary>
    /// Returns a hash of the entity's type and identity.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
