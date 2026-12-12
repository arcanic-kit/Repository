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
    /// Gets or sets whether, with <see cref="EnableTracing"/>, the SQL commands the Dapper repositories run are traced
    /// too: a client span per command (<c>SELECT Customer</c>), with the command's text without its values: literals
    /// become <c>?</c>, comments are dropped, and parameter values were never in it.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Most database drivers don't trace their commands (Microsoft.Data.Sqlite doesn't), and EF Core's instrumentation
    /// only traces EF Core's. Set this to <see langword="false"/> when the driver's own instrumentation already traces
    /// them, such as <c>AddSqlClientInstrumentation()</c> or Npgsql's <c>AddNpgsql()</c>, to avoid two spans per command.
    /// </remarks>
    public bool EnableSqlTracing { get; set; } = true;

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
