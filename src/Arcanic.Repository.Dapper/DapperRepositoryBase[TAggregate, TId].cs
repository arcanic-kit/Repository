using System.Data;
using System.Data.Common;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Internal;
using Dapper;

namespace Arcanic.Repository;

/// <summary>
/// What <see cref="DapperRepository{TAggregate, TId}"/> and <see cref="DapperReadRepository{TAggregate, TId}"/> share:
/// the connection, the table the default queries read, and query helpers. Derive from one of those two.
/// </summary>
/// <remarks>
/// Dapper maps rows to objects with code it generates at runtime, so these repositories aren't compatible with
/// Native AOT. Every query runs through the repository's connection and, when the session has one open, its transaction.
/// </remarks>
/// <typeparam name="TAggregate">The aggregate root.</typeparam>
/// <typeparam name="TId">The type of its identity.</typeparam>
public abstract class DapperRepositoryBase<TAggregate, TId>
    where TAggregate : AggregateRoot<TId>
    where TId : notnull
{
    private readonly IDbSession? _session;
    private readonly bool _reads;
    private readonly DbConnection? _connection;

    // A read repository (reads) queries on the session's read connection, which is the unit of work's unless Dapper has
    // a connection of its own next to EF Core; a write repository always on the unit of work's.
    private protected DapperRepositoryBase(IDbSession session, bool reads)
    {
        ArgumentNullException.ThrowIfNull(session);

        _session = session;
        _reads = reads;
    }

    private protected DapperRepositoryBase(DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        _connection = connection;
    }

    /// <summary>
    /// Gets the table the default queries read. Defaults to the aggregate's class name (<c>Product</c>).
    /// </summary>
    protected virtual string TableName => typeof(TAggregate).Name;

    /// <summary>
    /// Gets the column of the aggregate's identity in <see cref="TableName"/>. Defaults to <c>Id</c>.
    /// </summary>
    protected virtual string IdColumn => "Id";

    /// <summary>
    /// Gets the transaction commands must enlist in, if the repository's connection has one open: with Entity Framework
    /// Core, the <c>DbContext</c>'s current transaction. A read repository on a connection of its own has none.
    /// </summary>
    protected DbTransaction? Transaction => _session is null ? null : _reads ? _session.ReadTransaction : _session.CurrentTransaction;

    /// <summary>
    /// Gets the repository's connection, opened, for queries the helpers don't cover (multi-mapping, multiple results).
    /// Pass <see cref="Transaction"/> to the commands. Don't close or dispose it.
    /// </summary>
    /// <remarks>
    /// The commands of the helpers (<see cref="QueryAsync{T}"/>, ...) are traced as SQL spans; commands you run
    /// directly on this connection aren't, unless the database driver traces them itself.
    /// </remarks>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The open connection.</returns>
    protected async ValueTask<DbConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_session is not null)
        {
            return _reads
                ? await _session.GetOpenReadConnectionAsync(cancellationToken).ConfigureAwait(false)
                : await _session.GetOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_connection!.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }

        return _connection;
    }

    /// <summary>
    /// Runs a query and maps its rows.
    /// </summary>
    /// <typeparam name="T">The type of a row.</typeparam>
    /// <param name="sql">The query.</param>
    /// <param name="parameters">Its parameters, such as an anonymous object (<c>new { name }</c>).</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The rows.</returns>
    protected async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null, CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await DapperCommands.QueryAsync<T>(connection, Command(sql, parameters, cancellationToken)).ConfigureAwait(false);
        return rows.AsList();
    }

    /// <summary>
    /// Runs a query that returns at most one row, and maps it.
    /// </summary>
    /// <typeparam name="T">The type of the row.</typeparam>
    /// <param name="sql">The query.</param>
    /// <param name="parameters">Its parameters, such as an anonymous object (<c>new { id }</c>).</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The row, or <see langword="default"/> when there's none.</returns>
    /// <exception cref="InvalidOperationException">The query returned more than one row.</exception>
    protected async Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? parameters = null, CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await DapperCommands.QuerySingleOrDefaultAsync<T>(connection, Command(sql, parameters, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a query and returns the first column of its first row.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="sql">The query.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The value, or <see langword="default"/> when the query returns no row.</returns>
    protected async Task<T?> ExecuteScalarAsync<T>(string sql, object? parameters = null, CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await DapperCommands.ExecuteScalarAsync<T>(connection, Command(sql, parameters, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// The root with this identity, from <see cref="TableName"/>, or <see langword="null"/> when there's none.
    /// </summary>
    private protected Task<TAggregate?> SelectByIdAsync(TId id, CancellationToken cancellationToken) =>
        QuerySingleOrDefaultAsync<TAggregate>($"SELECT * FROM {TableName} WHERE {IdColumn} = @id", new { id }, cancellationToken);

    private CommandDefinition Command(string sql, object? parameters, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        return new CommandDefinition(sql, parameters, Transaction, cancellationToken: cancellationToken);
    }
}
