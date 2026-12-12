using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Client spans for the SQL commands repositories run themselves (Dapper's), following OpenTelemetry's database
/// semantic conventions: <c>SELECT Customer</c>, with <c>db.system.name</c>, <c>db.namespace</c>,
/// <c>db.operation.name</c>, <c>db.collection.name</c> and <c>db.query.text</c>, the command's text without its values
/// (<see cref="SqlStatement"/>).
/// </summary>
/// <remarks>
/// Check <see cref="IsEnabled"/> first and reach <see cref="TraceAsync{T}"/> from a separate method, so nothing is
/// allocated when nobody listens.
/// </remarks>
internal static class SqlTelemetry
{
    internal const string SystemNameTag = "db.system.name";
    internal const string NamespaceTag = "db.namespace";
    internal const string OperationNameTag = "db.operation.name";
    internal const string CollectionNameTag = "db.collection.name";
    internal const string QueryTextTag = "db.query.text";

    // Created without a version, like the repository source.
    internal static readonly ActivitySource ActivitySource = new(ArcanicRepositoryDiagnostics.SqlActivitySourceName);

    private static readonly ConcurrentDictionary<Type, string> SystemNames = new();

    internal static bool IsEnabled => ActivitySource.HasListeners();

    internal static async Task<T> TraceAsync<T>(DbConnection connection, string sql, Func<Task<T>> run, CancellationToken cancellationToken)
    {
        using var activity = Start(connection, sql);

        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            if (!RepositoryTelemetry.IsCancellation(exception, cancellationToken))
            {
                RepositoryTelemetry.RecordException(activity, exception);
            }

            throw;
        }
    }

    private static Activity? Start(DbConnection connection, string sql)
    {
        var systemName = SystemNames.GetOrAdd(connection.GetType(), SystemNameOf);
        var statement = SqlStatement.Parse(sql, systemName);
        var database = connection.Database;

        var activity = ActivitySource.StartActivity(SpanName(statement, database, systemName), ActivityKind.Client);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(SystemNameTag, systemName);

            if (!string.IsNullOrEmpty(database))
            {
                activity.SetTag(NamespaceTag, database);
            }

            if (statement.Operation is not null)
            {
                activity.SetTag(OperationNameTag, statement.Operation);
            }

            if (statement.Collection is not null)
            {
                activity.SetTag(CollectionNameTag, statement.Collection);
            }

            activity.SetTag(QueryTextTag, statement.QueryText);
        }

        return activity;
    }

    // {db.operation.name} {target}, the target being the table or else the database; whichever of the two is known;
    // or the database system.
    internal static string SpanName(SqlStatement statement, string? database, string systemName)
    {
        var target = statement.Collection ?? (string.IsNullOrEmpty(database) ? null : database);

        return (statement.Operation, target) switch
        {
            ({ } operation, { }) => operation + " " + target,
            ({ } operation, null) => operation,
            (null, { }) => target,
            (null, null) => systemName,
        };
    }

    // The conventions' db.system.name of the common ADO.NET providers, from the connection type, which the core
    // doesn't reference.
    internal static string SystemNameOf(Type connectionType) => connectionType.Name switch
    {
        "SqliteConnection" => "sqlite",
        "SqlConnection" => "microsoft.sql_server",
        "NpgsqlConnection" => "postgresql",
        "MySqlConnection" => "mysql",
        "OracleConnection" => "oracle.db",
        _ => connectionType.BaseType is { } baseType && baseType != typeof(DbConnection) ? SystemNameOf(baseType) : "other_sql",
    };
}
