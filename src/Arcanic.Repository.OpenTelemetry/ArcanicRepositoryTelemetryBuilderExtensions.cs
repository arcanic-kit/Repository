using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.OpenTelemetry.Internal;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    /// <param name="configure">Chooses whether tracing and metrics are enabled, and whether exception messages are recorded.</param>
    /// <returns>The builder.</returns>
    /// <remarks>
    /// <para>
    /// Every <c>IUnitOfWork.SaveChangesAsync</c> becomes a span (for example <c>SaveChanges AppDbContext</c>) tagged with
    /// the number of entries written, and is recorded in the <c>arcanic.repository.save.duration</c> histogram.
    /// </para>
    /// <para>
    /// Every asynchronous method of a repository derived from <c>EfCoreRepository</c> or <c>EfCoreReadRepository</c>,
    /// the built-in reads and the repository's own queries alike, becomes a span named after the method and the
    /// repository (<c>ListAsync</c> of <c>ProductReadRepository</c> becomes <c>List ProductReadRepository</c>), recorded
    /// in the <c>arcanic.repository.operation.duration</c> histogram. For that, the repository interfaces resolve a
    /// proxy that forwards every call to the repository (<see cref="System.Reflection.DispatchProxy"/>): resolve
    /// repositories through their interfaces (or <c>IUnitOfWork.GetRepository</c>), not their classes. Not traced:
    /// <c>AddAsync</c>, <c>Update</c> and <c>Remove</c>, which only stage changes, and methods returning a
    /// <see cref="ValueTask"/>. Under Native AOT, which can't generate the proxy, only the built-in reads are traced.
    /// The SQL itself is traced by the database instrumentation the application adds, whose spans become children of
    /// these.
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

        RepositoryTelemetry.RecordExceptionMessages = options.RecordExceptionMessages;

        if (options.EnableTracing)
        {
            builder.Services.ConfigureOpenTelemetryTracerProvider(static tracing =>
                tracing.AddSource(ArcanicRepositoryDiagnostics.ActivitySourceName));
        }

        if (options.EnableMetrics)
        {
            builder.Services.ConfigureOpenTelemetryMeterProvider(static metrics =>
                metrics.AddMeter(ArcanicRepositoryDiagnostics.MeterName));
        }

        if (options.EnableTracing || options.EnableMetrics)
        {
            builder.Services.TryAddSingleton<RepositoryDecorator, TracingRepositoryDecorator>();
        }

        return builder;
    }
}
