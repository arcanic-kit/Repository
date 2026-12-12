using System.Data.Common;
using Arcanic.Repository.Abstractions;

namespace Arcanic.Repository;

/// <summary>
/// The Dapper implementation of <see cref="IReadRepository{TAggregate, TId}"/>. Derive from it, implement the
/// aggregate's own read repository interface, and write its queries in SQL with the helpers
/// (<see cref="DapperRepositoryBase{TAggregate, TId}.QueryAsync{T}"/>, ...).
/// </summary>
/// <remarks>
/// <para>
/// The default <see cref="GetByIdAsync"/>, <see cref="ExistsAsync"/> and <see cref="CountAsync"/> read
/// <see cref="DapperRepositoryBase{TAggregate, TId}.TableName"/>, the aggregate's class name unless overridden, and map
/// its columns to the root's properties, without its child entities. Every member is virtual: override them to read the
/// aggregate whole.
/// </para>
/// <para>
/// Built with the scope's <see cref="IDbSession"/>, the repository reads through the session's read connection. Next
/// to Entity Framework Core, that's the <c>DbContext</c>'s, so it reads in the context's current transaction, unless
/// <c>UseDapper(connectionFactory)</c> gives Dapper a connection of its own, which reads outside any transaction. Built
/// with a <see cref="DbConnection"/>, it reads through that connection instead, for example a read replica the
/// application registers as a keyed service.
/// </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public abstract class DapperReadRepository<TAggregate, TId> : DapperRepositoryBase<TAggregate, TId>, IReadRepository<TAggregate, TId>
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DapperReadRepository{TAggregate, TId}"/> class that reads through the
    /// session's read connection: the unit of work's, or, next to EF Core with <c>UseDapper(connectionFactory)</c>, a
    /// connection of its own.
    /// </summary>
    /// <param name="session">The session of the current scope.</param>
    protected DapperReadRepository(IDbSession session)
        : base(session, reads: true)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DapperReadRepository{TAggregate, TId}"/> class that reads through a
    /// connection of its own, opened on first use.
    /// </summary>
    /// <param name="connection">The connection to read through. Its owner (the container, usually) disposes it.</param>
    protected DapperReadRepository(DbConnection connection)
        : base(connection)
    {
    }

    /// <inheritdoc />
    /// <remarks>Reads the root's row only, not its child entities: override it to read them.</remarks>
    public virtual Task<TAggregate?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        SelectByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public virtual async Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default) =>
        await ExecuteScalarAsync<long>($"SELECT COUNT(*) FROM {TableName} WHERE {IdColumn} = @id", new { id }, cancellationToken).ConfigureAwait(false) > 0;

    /// <inheritdoc />
    public virtual async Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        await ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {TableName}", cancellationToken: cancellationToken).ConfigureAwait(false);
}
