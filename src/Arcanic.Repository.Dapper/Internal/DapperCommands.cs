using System.Data.Common;
using Arcanic.Repository.Diagnostics;
using Dapper;

namespace Arcanic.Repository.Dapper.Internal;

/// <summary>
/// Runs the Dapper commands of the base repositories, each in a client span
/// (<see cref="RepositoryInstrumentation.TraceSqlAsync"/>) when someone listens: the database drivers mostly don't trace
/// commands themselves (Microsoft.Data.Sqlite doesn't).
/// </summary>
internal static class DapperCommands
{
    public static Task<IEnumerable<T>> QueryAsync<T>(DbConnection connection, CommandDefinition command) =>
        RepositoryInstrumentation.IsSqlEnabled
            ? TraceAsync(connection, command, static (connection, command) => connection.QueryAsync<T>(command))
            : connection.QueryAsync<T>(command);

    public static Task<T?> QuerySingleOrDefaultAsync<T>(DbConnection connection, CommandDefinition command) =>
        RepositoryInstrumentation.IsSqlEnabled
            ? TraceAsync(connection, command, static (connection, command) => connection.QuerySingleOrDefaultAsync<T>(command))
            : connection.QuerySingleOrDefaultAsync<T>(command);

    public static Task<T?> ExecuteScalarAsync<T>(DbConnection connection, CommandDefinition command) =>
        RepositoryInstrumentation.IsSqlEnabled
            ? TraceAsync(connection, command, static (connection, command) => connection.ExecuteScalarAsync<T>(command))
            : connection.ExecuteScalarAsync<T>(command);

    public static Task<int> ExecuteAsync(DbConnection connection, CommandDefinition command) =>
        RepositoryInstrumentation.IsSqlEnabled
            ? TraceAsync(connection, command, static (connection, command) => connection.ExecuteAsync(command))
            : connection.ExecuteAsync(command);

    // The traced path is its own method, so its closure is only allocated when telemetry listens.
    private static Task<TResult> TraceAsync<TResult>(DbConnection connection, CommandDefinition command, Func<DbConnection, CommandDefinition, Task<TResult>> run) =>
        RepositoryInstrumentation.TraceSqlAsync(connection, command.CommandText, () => run(connection, command), command.CancellationToken);
}
