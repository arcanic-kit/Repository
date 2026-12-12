using Arcanic.Repository.Diagnostics;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Arcanic.Repository;

/// <summary>
/// Registers OpenTelemetry support on <see cref="IArcanicRepositoryBuilder"/>.
/// </summary>
public static class ArcanicRepositoryTelemetryBuilderExtensions
{
    /// <summary>
    /// Sends the repositories' spans and metrics to the application's OpenTelemetry pipeline.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configure">Chooses whether tracing, SQL tracing and metrics are enabled, and whether exception messages are recorded.</param>
    /// <returns>The builder.</returns>
    /// <remarks>
    /// <para>
    /// Every <c>IUnitOfWork.SaveChangesAsync</c> becomes a span (for example <c>SaveChanges AppDbContext</c>) tagged with
    /// the number of entries written, and is recorded in the <c>arcanic.repository.save.duration</c> histogram.
    /// </para>
    /// <para>
    /// Every asynchronous method of a repository (EF Core, Dapper or your own), the built-in reads and the repository's own queries alike, becomes a span named after the method and the
    /// repository (<c>ListAsync</c> of <c>ProductReadRepository</c> becomes <c>List ProductReadRepository</c>), recorded
    /// in the <c>arcanic.repository.operation.duration</c> histogram. For that, a source generator shipped with this
    /// package writes, at compile time, a decorator for each repository interface of the project that references the
    /// package: resolve repositories through their interfaces (or <c>IUnitOfWork.GetRepository</c>), not their classes.
    /// No reflection is involved, so it works with trimming and Native AOT. Not traced: <c>AddAsync</c>, <c>Update</c>
    /// and <c>Remove</c>, which only stage changes, synchronous methods, generic methods, and methods with <c>ref</c>,
    /// <c>out</c> or <c>in</c> parameters.
    /// </para>
    /// <para>
    /// The SQL of the Dapper repositories becomes client spans under these (<c>SELECT Customer</c>), unless
    /// <see cref="ArcanicRepositoryTelemetryOptions.EnableSqlTracing"/> is off. EF Core's SQL is traced by its own
    /// instrumentation, which the application adds (<c>AddEntityFrameworkCoreInstrumentation()</c>).
    /// </para>
    /// <para>
    /// This only subscribes the library's sources to the tracer and meter providers the application builds with
    /// <c>services.AddOpenTelemetry()</c>. The application still configures those providers and their exporters,
    /// for example with <c>.UseOtlpExporter()</c>. Without OpenTelemetry set up, this method has no effect.
    /// Calling it more than once is harmless.
    /// </para>
    /// </remarks>
    public static IArcanicRepositoryBuilder AddTelemetry(this IArcanicRepositoryBuilder builder, Action<ArcanicRepositoryTelemetryOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new ArcanicRepositoryTelemetryOptions();
        configure?.Invoke(options);

        RepositoryInstrumentation.RecordExceptionMessages = options.RecordExceptionMessages;

        if (options.EnableTracing)
        {
            builder.Services.ConfigureOpenTelemetryTracerProvider(static tracing =>
                tracing.AddSource(ArcanicRepositoryDiagnostics.ActivitySourceName));

            if (options.EnableSqlTracing)
            {
                builder.Services.ConfigureOpenTelemetryTracerProvider(static tracing =>
                    tracing.AddSource(ArcanicRepositoryDiagnostics.SqlActivitySourceName));
            }
        }

        if (options.EnableMetrics)
        {
            builder.Services.ConfigureOpenTelemetryMeterProvider(static metrics =>
                metrics.AddMeter(ArcanicRepositoryDiagnostics.MeterName));
        }

        return builder;
    }
}
