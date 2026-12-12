using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Client spans for the SQL commands repositories run themselves (Dapper's), following OpenTelemetry's database
/// semantic conventions: <c>SELECT main</c>, with <c>db.system.name</c>, <c>db.namespace</c>, <c>db.operation.name</c>
/// and <c>db.query.text</c>, the command's text with its parameter names, never their values.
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
    internal const string QueryTextTag = "db.query.text";

    // Created without a version, like the repository source.
    internal static readonly ActivitySource ActivitySource = new(ArcanicRepositoryDiagnostics.SqlActivitySourceName);

    private static readonly ConcurrentDictionary<Type, string> SystemNames = new();

    private static readonly string[] Operations = ["SELECT", "INSERT", "UPDATE", "DELETE", "MERGE"];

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
        var operation = OperationOf(sql);
        var database = connection.Database;
        var systemName = SystemNames.GetOrAdd(connection.GetType(), SystemNameOf);

        // {db.operation.name} {db.namespace}, or whichever of the two is known, or the database system.
        var name = (operation, string.IsNullOrEmpty(database)) switch
        {
            (not null, false) => operation + " " + database,
            (not null, true) => operation,
            (null, false) => database,
            (null, true) => systemName,
        };

        var activity = ActivitySource.StartActivity(name, ActivityKind.Client);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(SystemNameTag, systemName);

            if (!string.IsNullOrEmpty(database))
            {
                activity.SetTag(NamespaceTag, database);
            }

            if (operation is not null)
            {
                activity.SetTag(OperationNameTag, operation);
            }

            activity.SetTag(QueryTextTag, sql);
        }

        return activity;
    }

    // The command's first keyword, when it's one of the single operations the conventions name.
    internal static string? OperationOf(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        var length = 0;
        while (length < text.Length && char.IsAsciiLetter(text[length]))
        {
            length++;
        }

        var keyword = text[..length];
        foreach (var operation in Operations)
        {
            if (keyword.Equals(operation, StringComparison.OrdinalIgnoreCase))
            {
                return operation;
            }
        }

        return null;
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
