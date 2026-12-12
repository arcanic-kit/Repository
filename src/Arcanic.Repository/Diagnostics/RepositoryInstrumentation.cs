using System.ComponentModel;
using System.Data.Common;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Infrastructure for the add-on packages (<c>Arcanic.Repository.OpenTelemetry</c>, <c>Arcanic.Repository.Dapper</c>) and
/// the tracing decorators the OpenTelemetry package's source generator writes into the project that holds the
/// repositories. Not meant to be called from application code.
/// </summary>
/// <remarks>
/// Public, so the add-ons and the generated code use no internals and depend on this package's version or any later
/// one: change these members like any public API, only by adding to them.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RepositoryInstrumentation
{
    /// <summary>
    /// <see langword="true"/> when a trace listener or a listener of the operation duration histogram is subscribed,
    /// so a repository call must go through <see cref="StartOperation"/>. Otherwise the decorator forwards it as it is.
    /// </summary>
    public static bool IsEnabled => RepositoryTelemetry.IsOperationEnabled;

    /// <summary>
    /// Starts a repository operation: its span, named after the method and the repository (<c>GetByIdAsync</c> of
    /// <c>ProductRepository</c> becomes <c>GetById ProductRepository</c>), becomes <see cref="System.Diagnostics.Activity.Current"/>
    /// until <see cref="RepositoryOperation.Complete"/> ends it and records its duration.
    /// </summary>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="aggregateType">The aggregate root.</param>
    /// <param name="isReadRepository">Whether the repository is the read side (an <c>EfCoreReadRepository</c>).</param>
    /// <param name="method">The repository method, which names the operation once its <c>Async</c> suffix is removed.</param>
    /// <param name="cancellationToken">The token the operation runs with. A cancellation through it is not an error.</param>
    public static RepositoryOperation StartOperation(
        Type repositoryType,
        Type aggregateType,
        bool isReadRepository,
        string method,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repositoryType);
        ArgumentNullException.ThrowIfNull(aggregateType);
        ArgumentNullException.ThrowIfNull(method);

        var kind = isReadRepository ? RepositoryKind.Read : RepositoryKind.Write;
        return new RepositoryOperation(RepositoryTelemetry.StartOperation(method, kind, repositoryType, aggregateType), cancellationToken);
    }

    /// <summary>
    /// Registers the decorator that wraps <paramref name="repositoryType"/> when it's resolved as
    /// <paramref name="serviceType"/>. The generated code calls it from a module initializer.
    /// </summary>
    /// <param name="serviceType">The repository interface.</param>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="decorate">Wraps an instance of <paramref name="repositoryType"/> in an object implementing <paramref name="serviceType"/>.</param>
    public static void RegisterDecorator(Type serviceType, Type repositoryType, Func<object, object> decorate)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        ArgumentNullException.ThrowIfNull(repositoryType);
        ArgumentNullException.ThrowIfNull(decorate);

        RepositoryDecorators.Register(serviceType, repositoryType, decorate);
    }

    /// <summary>
    /// Gets or sets whether span statuses and exception events include <see cref="Exception.Message"/>, which may
    /// contain user input and, from a database, values of the rows. Process-wide, like the activity source itself:
    /// <c>AddTelemetry</c> sets it from its options.
    /// </summary>
    public static bool RecordExceptionMessages
    {
        get => RepositoryTelemetry.RecordExceptionMessages;
        set => RepositoryTelemetry.RecordExceptionMessages = value;
    }

    /// <summary>
    /// <see langword="true"/> when a listener is subscribed to the SQL source
    /// (<see cref="ArcanicRepositoryDiagnostics.SqlActivitySourceName"/>), so a command must go through
    /// <see cref="TraceSqlAsync"/>. Otherwise run it as it is: nothing is allocated for telemetry.
    /// </summary>
    public static bool IsSqlEnabled => SqlTelemetry.IsEnabled;

    /// <summary>
    /// Runs a SQL command in a client span named after its operation and table (<c>SELECT Customer</c>), with the
    /// database's attributes and the command's text without its values. An exception marks the span as failed, unless
    /// it's the cancellation <paramref name="cancellationToken"/> requested.
    /// </summary>
    /// <typeparam name="T">The command's result.</typeparam>
    /// <param name="connection">The connection the command runs on, which names the database and its system.</param>
    /// <param name="sql">The command's text.</param>
    /// <param name="run">Runs the command.</param>
    /// <param name="cancellationToken">The token the command runs with.</param>
    /// <returns>The command's result.</returns>
    public static Task<T> TraceSqlAsync<T>(DbConnection connection, string sql, Func<Task<T>> run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(run);

        return SqlTelemetry.TraceAsync(connection, sql, run, cancellationToken);
    }
}

/// <summary>
/// A repository operation in progress, from <see cref="RepositoryInstrumentation.StartOperation"/>. Not meant to be used
/// from application code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct RepositoryOperation
{
    private readonly RepositoryTelemetry.OperationScope _scope;
    private readonly CancellationToken _cancellationToken;

    internal RepositoryOperation(RepositoryTelemetry.OperationScope scope, CancellationToken cancellationToken)
    {
        _scope = scope;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Ends the span and records the duration. An <paramref name="exception"/> marks both as failed, unless it's the
    /// cancellation the operation's token requested.
    /// </summary>
    /// <param name="exception">The exception the operation threw, if any.</param>
    public void Complete(Exception? exception = null) => _scope.Complete(exception, _cancellationToken);
}
