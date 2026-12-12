using Arcanic.Repository.Configuration;
using Microsoft.Data.Sqlite;

namespace Arcanic.Repository;

/// <summary>
/// Gives the Dapper repositories a SQLite connection of their own.
/// </summary>
public static class ArcanicRepositoryDapperSqliteExtensions
{
    /// <summary>
    /// Gives the Dapper repositories a <see cref="SqliteConnection"/> of each scope's own, and registers the SQLite type
    /// handlers (<see cref="DapperConfigurationSqliteExtensions.AddSqliteTypeHandlers"/>).
    /// </summary>
    /// <remarks>
    /// Short for <c>UseDapper(_ =&gt; new SqliteConnection(connectionString), dapper =&gt; dapper.AddSqliteTypeHandlers())</c>:
    /// on Dapper alone, the connection is the database session; next to Entity Framework Core, the unit of work saves
    /// through the <c>DbContext</c> and the connection serves the read repositories only. The connection is created on
    /// first use and disposed with the scope.
    /// </remarks>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The SQLite connection string, such as <c>Data Source=app.db</c>.</param>
    /// <param name="configure">Configures Dapper further, after the SQLite type handlers. Optional.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Dapper already has a connection of another type.</exception>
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
