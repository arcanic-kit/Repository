namespace Arcanic.Repository;

/// <summary>
/// Options for <see cref="ArcanicRepositoryTelemetryBuilderExtensions.AddTelemetry"/>.
/// </summary>
public class ArcanicRepositoryTelemetryOptions
{
    /// <summary>
    /// Gets or sets whether save and repository spans are added to the application's OpenTelemetry tracer provider.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool EnableTracing { get; set; } = true;

    /// <summary>
    /// Gets or sets whether save and repository metrics are added to the application's OpenTelemetry meter provider.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool EnableMetrics { get; set; } = true;

    /// <summary>
    /// Gets or sets whether exception messages are recorded in span statuses and exception events.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Exception messages from the database can contain the values of the rows being written, such as the duplicate
    /// key of a unique constraint violation. Set this to <see langword="false"/> to keep them out of your telemetry
    /// backend: failed spans still get the <c>Error</c> status, <c>error.type</c>, and the types and stack traces of
    /// the exception and its inner exceptions. The setting applies to the whole process, like the library's activity
    /// source.
    /// </remarks>
    public bool RecordExceptionMessages { get; set; } = true;
}
