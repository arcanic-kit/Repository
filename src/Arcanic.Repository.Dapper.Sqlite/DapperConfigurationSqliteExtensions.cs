using Arcanic.Repository.Configuration;

namespace Arcanic.Repository;

/// <summary>
/// Configures Dapper for SQLite.
/// </summary>
public static class DapperConfigurationSqliteExtensions
{
    /// <summary>
    /// Has Dapper read and write values as Entity Framework Core stores them on SQLite: a <see cref="Guid"/> as uppercase
    /// text (<see cref="SqliteGuidTypeHandler"/>).
    /// </summary>
    /// <remarks>
    /// Next to EF Core on SQLite: <c>UseEntityFrameworkCore&lt;TDbContext&gt;().UseDapper(dapper =&gt; dapper.AddSqliteTypeHandlers())</c>.
    /// <c>UseDapperSqlite</c> registers them itself. Dapper's handlers are process-wide.
    /// </remarks>
    /// <param name="configuration">The Dapper configuration.</param>
    public static void AddSqliteTypeHandlers(this DapperConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        configuration.AddTypeHandler(new SqliteGuidTypeHandler());
    }
}
