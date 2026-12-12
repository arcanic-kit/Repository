using Arcanic.Repository.Configuration;
using Microsoft.Data.Sqlite;

namespace Arcanic.Repository;

/// <summary>
/// Registers Dapper on SQLite as the database session of the unit of work.
/// </summary>
public static class ArcanicRepositoryDapperSqliteExtensions
{
    /// <summary>
    /// Makes a <see cref="SqliteConnection"/> of each scope's own the database session, for an application on Dapper alone
    /// on SQLite, and registers the SQLite type handlers (<see cref="DapperConfigurationSqliteExtensions.AddSqliteTypeHandlers"/>).
    /// </summary>
    /// <remarks>
    /// Short for <c>UseDapper(_ =&gt; new SqliteConnection(connectionString), dapper =&gt; dapper.AddSqliteTypeHandlers())</c>.
    /// The connection is created on first use and disposed with the scope. Next to Entity Framework Core, call
    /// <c>UseEntityFrameworkCore&lt;TDbContext&gt;().UseDapper(dapper =&gt; dapper.AddSqliteTypeHandlers())</c> instead.
    /// </remarks>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The SQLite connection string, such as <c>Data Source=app.db</c>.</param>
    /// <param name="configure">Configures Dapper further, after the SQLite type handlers. Optional.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseDapperSqlite(
        this IArcanicRepositoryBuilder builder,
        string connectionString,
        Action<DapperConfiguration>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return builder.UseDapper(
            _ => new SqliteConnection(connectionString),
            dapper =>
            {
                dapper.AddSqliteTypeHandlers();
                configure?.Invoke(dapper);
            });
    }
}
