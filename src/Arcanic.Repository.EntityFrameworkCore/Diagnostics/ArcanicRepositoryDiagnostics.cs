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
    /// work (<c>SaveChanges {DbContext}</c>) and for every asynchronous repository method (<c>List ProductReadRepository</c>
    /// for <c>ListAsync</c>). Without <c>AddTelemetry()</c>, only the built-in reads (<c>GetById</c>, <c>Exists</c>,
    /// <c>Count</c>) of the repository methods are traced.
    /// </summary>
    public const string ActivitySourceName = "Arcanic.Repository";

    /// <summary>
    /// The name of the <see cref="System.Diagnostics.Metrics.Meter"/> that records repository metrics.
    /// </summary>
    public const string MeterName = "Arcanic.Repository";

    /// <summary>
    /// The name of the histogram recording the duration, in seconds, of every repository operation: the asynchronous
    /// methods of a repository, or only its built-in reads without <c>AddTelemetry()</c>.
    /// </summary>
    public const string OperationDurationMetricName = "arcanic.repository.operation.duration";

    /// <summary>
    /// The name of the histogram recording the duration, in seconds, of every <c>IUnitOfWork.SaveChangesAsync</c>.
    /// </summary>
    public const string SaveDurationMetricName = "arcanic.repository.save.duration";
}
