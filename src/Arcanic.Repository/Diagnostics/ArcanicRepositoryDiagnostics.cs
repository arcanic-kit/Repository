namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Names of the telemetry sources Arcanic Repository emits through <see cref="System.Diagnostics.ActivitySource"/>
/// and <see cref="System.Diagnostics.Metrics.Meter"/>.
/// </summary>
/// <remarks>
/// Nothing is recorded until a listener subscribes. With OpenTelemetry, call <c>AddTelemetry()</c> on the repository
/// builder (package <c>Arcanic.Repository.OpenTelemetry</c>), or subscribe manually with
/// <c>AddSource(ArcanicRepositoryDiagnostics.ActivitySourceName)</c> and <c>AddMeter(ArcanicRepositoryDiagnostics.MeterName)</c>.
/// </remarks>
public static class ArcanicRepositoryDiagnostics
{
    /// <summary>
    /// The name of the <see cref="System.Diagnostics.ActivitySource"/> that emits a span for every save of the unit of
    /// work (<c>SaveChanges {Context}</c>: the <c>DbContext</c>, or the connection type with Dapper) and for every asynchronous repository method (<c>List ProductReadRepository</c>
    /// for <c>ListAsync</c>). Repository methods are traced by the decorators the source generator of
    /// <c>Arcanic.Repository.OpenTelemetry</c> writes into the project that holds the repositories.
    /// </summary>
    public const string ActivitySourceName = "Arcanic.Repository";

    /// <summary>
    /// The name of the <see cref="System.Diagnostics.ActivitySource"/> that emits a client span for every SQL command a
    /// Dapper repository runs (<c>SELECT Customer</c>), following OpenTelemetry's database semantic conventions. EF Core's
    /// commands aren't on it: its own instrumentation traces them.
    /// </summary>
    /// <remarks>
    /// A source of its own, so an application whose database driver already traces commands (SqlClient, Npgsql) can
    /// leave it out: <c>AddTelemetry(o =&gt; o.EnableSqlTracing = false)</c>.
    /// </remarks>
    public const string SqlActivitySourceName = "Arcanic.Repository.Sql";

    /// <summary>
    /// The name of the <see cref="System.Diagnostics.Metrics.Meter"/> that records repository metrics.
    /// </summary>
    public const string MeterName = "Arcanic.Repository";

    /// <summary>
    /// The name of the histogram recording the duration, in seconds, of every repository operation: the asynchronous
    /// methods of a repository, traced by the decorators the source generator of <c>Arcanic.Repository.OpenTelemetry</c> writes.
    /// </summary>
    public const string OperationDurationMetricName = "arcanic.repository.operation.duration";

    /// <summary>
    /// The name of the histogram recording the duration, in seconds, of every <c>IUnitOfWork.SaveChangesAsync</c>.
    /// </summary>
    public const string SaveDurationMetricName = "arcanic.repository.save.duration";
}
