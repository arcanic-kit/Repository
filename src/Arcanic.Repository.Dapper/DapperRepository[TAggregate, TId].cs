using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Internal;
using Dapper;

namespace Arcanic.Repository;

/// <summary>
/// The Dapper implementation of <see cref="IRepository{TAggregate, TId}"/>. Derive from it, implement
/// <see cref="AddAsync"/> and <see cref="Update"/> with the SQL that writes the aggregate, and the aggregate's own
/// queries with the helpers (<see cref="DapperRepositoryBase{TAggregate, TId}.QueryAsync{T}"/>, ...).
/// </summary>
/// <remarks>
/// <para>
/// Writes are staged, as with Entity Framework Core: <see cref="Stage"/> records a command, and
/// <see cref="IUnitOfWork.SaveChangesAsync"/> runs every staged command of the scope, in order, in one transaction.
/// Nothing reaches the database before the save, and a scope that doesn't save writes nothing. Queries don't see the
/// staged writes, and nothing is tracked: call <see cref="Update"/> after changing an aggregate.
/// </para>
/// <para>
/// Next to Entity Framework Core (<c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c>), the repository runs on the
/// <c>DbContext</c>'s connection, and its staged commands run after the context's changes, in the same transaction.
/// </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public abstract class DapperRepository<TAggregate, TId> : DapperRepositoryBase<TAggregate, TId>, IRepository<TAggregate, TId>
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DapperRepository{TAggregate, TId}"/> class.
    /// </summary>
    /// <param name="session">The session of the current scope, which saves the staged commands.</param>
    protected DapperRepository(IDbSession session)
        : base(session, reads: false)
    {
        Session = session;
    }

    /// <summary>
    /// Gets the session of the current scope, which saves the staged commands.
    /// </summary>
    protected IDbSession Session { get; }

    /// <inheritdoc />
    /// <remarks>Reads the root's row only, not its child entities: override it to read them.</remarks>
    public virtual Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        SelectByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Stage the inserts of the root and its child entities with <see cref="Stage"/>.</remarks>
    public abstract Task AddAsync(TAggregate aggregate, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    /// <remarks>
    /// Stage the commands that bring the stored aggregate up to date with <see cref="Stage"/>: the root's update, and the
    /// inserts, updates and deletes of its child entities.
    /// </remarks>
    public abstract void Update(TAggregate aggregate);

    /// <inheritdoc />
    /// <remarks>
    /// Stages <c>DELETE FROM {TableName} WHERE {IdColumn} = @id</c>: the child entities go with it when the database
    /// cascades the delete. Override it to delete them first.
    /// </remarks>
    public virtual void Remove(TAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        Stage($"DELETE FROM {TableName} WHERE {IdColumn} = @id", new { id = aggregate.Id });
    }

    /// <summary>
    /// Stages a command, which <see cref="IUnitOfWork.SaveChangesAsync"/> runs in the save's transaction, after the
    /// commands staged before it.
    /// </summary>
    /// <param name="sql">The command, such as an <c>INSERT</c>, <c>UPDATE</c> or <c>DELETE</c>.</param>
    /// <param name="parameters">Its parameters, such as an anonymous object or the aggregate itself.</param>
    protected void Stage(string sql, object? parameters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        Session.Stage((connection, transaction, cancellationToken) =>
            DapperCommands.ExecuteAsync(connection, new CommandDefinition(sql, parameters, transaction, cancellationToken: cancellationToken)));
    }
}
