using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// The activity source and meter of Arcanic Repository, shared with its OpenTelemetry add-on.
/// </summary>
/// <remarks>
/// <para>
/// Both are static: one source and one meter for the process. Callers check <see cref="IsOperationEnabled"/> or
/// <see cref="IsSaveEnabled"/> before doing any instrumentation work, and reach the traced path through a separate
/// method, so a call costs nothing extra when nobody listens.
/// </para>
/// <para>
/// <c>Arcanic.Repository.OpenTelemetry</c> uses these members and depends on the exact version of this package it was
/// built with (<c>ExactProjectReferenceVersions</c>, <c>src/Directory.Build.targets</c>), so they can change in any release.
/// </para>
/// <para>
/// Kept in sync with <c>MediatorTelemetry</c> in Arcanic.Mediator and <c>EndpointTelemetry</c> in Arcanic.Endpoints:
/// the libraries share no package, so <see cref="RecordException"/>, <see cref="DescribeWithoutMessages"/>, the
/// cancellation rule (<see cref="IsCancellation"/>) and <c>TypeNames</c> are copies. A fix to one belongs in the others,
/// so that traces of the kit read the same.
/// </para>
/// </remarks>
internal static class RepositoryTelemetry
{
    internal const string OperationTag = "arcanic.repository.operation";
    internal const string RepositoryKindTag = "arcanic.repository.kind";
    internal const string RepositoryTypeTag = "arcanic.repository.type";
    internal const string AggregateTypeTag = "arcanic.repository.aggregate.type";
    internal const string DbContextTypeTag = "arcanic.repository.db_context.type";
    internal const string EntriesWrittenTag = "arcanic.repository.save.entries_written";
    internal const string ErrorTypeTag = "error.type";

    // Created without a version, so traces and metrics carry no instrumentation scope version.
    internal static readonly ActivitySource ActivitySource = new(ArcanicRepositoryDiagnostics.ActivitySourceName);

    internal static readonly Meter Meter = new(ArcanicRepositoryDiagnostics.MeterName);

    // Bucket boundaries suit database round trips, from 500 µs to 10 s.
    private static readonly double[] DurationBuckets = [0.0005, 0.001, 0.0025, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10];

    /// <summary>
    /// Duration of a repository operation, in seconds.
    /// </summary>
    internal static readonly Histogram<double> OperationDuration = Meter.CreateHistogram(
        ArcanicRepositoryDiagnostics.OperationDurationMetricName,
        unit: "s",
        description: "Duration of the repository operations: the asynchronous methods of a repository.",
        tags: null,
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = DurationBuckets });

    /// <summary>
    /// Duration of a unit of work save, in seconds.
    /// </summary>
    internal static readonly Histogram<double> SaveDuration = Meter.CreateHistogram(
        ArcanicRepositoryDiagnostics.SaveDurationMetricName,
        unit: "s",
        description: "Duration of IUnitOfWork.SaveChangesAsync: every change the scope staged, saved in one transaction.",
        tags: null,
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = DurationBuckets });

    private static readonly ConcurrentDictionary<(string Method, Type Type), OperationNames> OperationNamesCache = new();

    private static readonly ConcurrentDictionary<Type, string> SaveSpanNames = new();

    private static volatile bool _recordExceptionMessages = true;

    /// <summary>
    /// Whether span statuses and exception events include <see cref="Exception.Message"/>, which may contain user
    /// input (and, from a database, values of the rows). Process-wide, like the activity source itself; set through
    /// <c>AddTelemetry</c>.
    /// </summary>
    internal static bool RecordExceptionMessages
    {
        get => _recordExceptionMessages;
        set => _recordExceptionMessages = value;
    }

    /// <summary>
    /// <see langword="true"/> when a trace listener or a listener of <see cref="OperationDuration"/> is subscribed,
    /// so a repository read must be instrumented.
    /// </summary>
    internal static bool IsOperationEnabled => ActivitySource.HasListeners() || OperationDuration.Enabled;

    /// <summary>
    /// <see langword="true"/> when a trace listener or a listener of <see cref="SaveDuration"/> is subscribed,
    /// so a save must be instrumented.
    /// </summary>
    internal static bool IsSaveEnabled => ActivitySource.HasListeners() || SaveDuration.Enabled;

    // The repository whose method the tracing proxy of Arcanic.Repository.OpenTelemetry is calling on this thread, if
    // any: the proxy already traces that call, so the built-in reads it reaches don't trace it a second time.
    [ThreadStatic]
    private static object? _tracedRepository;

    /// <summary>
    /// Gets or sets the repository whose method the tracing proxy is calling on this thread. The proxy sets it around
    /// the synchronous part of the call, and restores the previous value after.
    /// </summary>
    internal static object? TracedRepository
    {
        get => _tracedRepository;
        set => _tracedRepository = value;
    }

    /// <summary>
    /// <see langword="true"/> when a built-in read of <paramref name="repository"/> must trace itself: telemetry listens,
    /// and the tracing proxy isn't already tracing the call.
    /// </summary>
    internal static bool ShouldTraceOperation(object repository) =>
        IsOperationEnabled && !ReferenceEquals(_tracedRepository, repository);

    /// <summary>
    /// Starts a repository operation: its span, named after the method and the repository (<c>GetByIdAsync</c> of
    /// <c>ProductRepository</c> becomes <c>GetById ProductRepository</c>), becomes <see cref="Activity.Current"/>.
    /// <see cref="OperationScope.Complete"/> ends it and records its duration.
    /// </summary>
    /// <param name="method">The repository method, which names the operation once its <c>Async</c> suffix is removed.</param>
    /// <param name="kind">Whether the repository is the write or the read side.</param>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="aggregateType">The aggregate root.</param>
    internal static OperationScope StartOperation(string method, RepositoryKind kind, Type repositoryType, Type aggregateType)
    {
        var startTimestamp = Stopwatch.GetTimestamp();
        var names = OperationNamesCache.GetOrAdd((method, repositoryType), static key => OperationNames.Of(key.Method, key.Type));
        var activity = StartActivity(names, kind, repositoryType, aggregateType);

        return new OperationScope(activity, names, kind, repositoryType, aggregateType, startTimestamp);
    }

    /// <summary>
    /// Runs a repository operation inside its span (see <see cref="StartOperation"/>) and records its duration.
    /// </summary>
    /// <remarks>
    /// The span starts inside this async method, so it's <see cref="Activity.Current"/> while the operation runs
    /// (database spans, from EF Core or the ADO.NET provider's instrumentation, become its children), and the caller's
    /// current activity is unchanged once it completes.
    /// </remarks>
    /// <param name="method">The repository method, which names the operation once its <c>Async</c> suffix is removed.</param>
    /// <param name="kind">Whether the repository is the write or the read side.</param>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="aggregateType">The aggregate root.</param>
    /// <param name="operation">The operation, given <paramref name="cancellationToken"/>.</param>
    /// <param name="cancellationToken">The token the operation runs with. A cancellation through it is not an error.</param>
    internal static async Task<TResult> TraceOperationAsync<TResult>(
        string method,
        RepositoryKind kind,
        Type repositoryType,
        Type aggregateType,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken)
    {
        var scope = StartOperation(method, kind, repositoryType, aggregateType);

        try
        {
            var result = await operation(cancellationToken).ConfigureAwait(false);

            scope.Complete(exception: null, cancellationToken);
            return result;
        }
        catch (Exception exception)
        {
            scope.Complete(exception, cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// A repository operation in progress, from <see cref="StartOperation"/>.
    /// </summary>
    internal readonly struct OperationScope
    {
        private readonly OperationNames _names;
        private readonly RepositoryKind _kind;
        private readonly Type _repositoryType;
        private readonly Type _aggregateType;
        private readonly long _startTimestamp;

        internal OperationScope(Activity? activity, OperationNames names, RepositoryKind kind, Type repositoryType, Type aggregateType, long startTimestamp)
        {
            Activity = activity;
            _names = names;
            _kind = kind;
            _repositoryType = repositoryType;
            _aggregateType = aggregateType;
            _startTimestamp = startTimestamp;
        }

        /// <summary>The operation's span, if a listener sampled it.</summary>
        public Activity? Activity { get; }

        /// <summary>
        /// Ends the span and records the duration. An <paramref name="exception"/> marks both as failed, unless it's
        /// the cancellation <paramref name="cancellationToken"/> requested.
        /// </summary>
        public void Complete(Exception? exception, CancellationToken cancellationToken)
        {
            if (exception is not null && IsCancellation(exception, cancellationToken))
            {
                exception = null;
            }

            if (exception is not null)
            {
                RecordException(Activity, exception);
            }

            RecordOperationDuration(_names, _kind, _repositoryType, _aggregateType, _startTimestamp, exception);
            Activity?.Dispose();
        }
    }

    /// <summary>
    /// Runs a unit of work save inside its <c>SaveChanges {DbContext}</c> span, tagged with the number of entries
    /// written, and records its duration.
    /// </summary>
    /// <param name="dbContextType">The context that saves.</param>
    /// <param name="save">The save.</param>
    /// <param name="cancellationToken">The token the save runs with. A cancellation through it is not an error.</param>
    internal static async Task<int> TraceSaveAsync(Type dbContextType, Func<Task<int>> save, CancellationToken cancellationToken)
    {
        var startTimestamp = Stopwatch.GetTimestamp();
        using var activity = StartSave(dbContextType);

        try
        {
            var written = await save().ConfigureAwait(false);

            if (activity is { IsAllDataRequested: true })
            {
                activity.SetTag(EntriesWrittenTag, written);
            }

            RecordSaveDuration(dbContextType, startTimestamp, exception: null);
            return written;
        }
        catch (Exception exception) when (IsCancellation(exception, cancellationToken))
        {
            RecordSaveDuration(dbContextType, startTimestamp, exception: null);
            throw;
        }
        catch (Exception exception)
        {
            RecordException(activity, exception);
            RecordSaveDuration(dbContextType, startTimestamp, exception);
            throw;
        }
    }

    /// <summary>
    /// <see langword="true"/> when <paramref name="exception"/> is the cancellation the caller asked for through
    /// <paramref name="cancellationToken"/>, which telemetry doesn't count as an error. A cancellation the token
    /// didn't request, such as a command timeout, still is one.
    /// </summary>
    internal static bool IsCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    /// <summary>
    /// Marks <paramref name="activity"/> as failed with an <c>error.type</c> tag, and attaches the exception as a span
    /// event. Without <see cref="RecordExceptionMessages"/>, the message is left out of both.
    /// </summary>
    internal static void RecordException(Activity? activity, Exception exception)
    {
        if (activity is null)
        {
            return;
        }

        var recordMessages = RecordExceptionMessages;
        activity.SetStatus(ActivityStatusCode.Error, recordMessages ? exception.Message : null);

        if (!activity.IsAllDataRequested)
        {
            return;
        }

        activity.SetTag(ErrorTypeTag, exception.GetType().FullName);

        if (recordMessages)
        {
            activity.AddException(exception);
        }
        else
        {
            // The standard exception event without exception.message.
            activity.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
            {
                { "exception.type", exception.GetType().FullName },
                { "exception.stacktrace", DescribeWithoutMessages(exception) },
            }));
        }
    }

    /// <summary>
    /// The exception as <see cref="Exception.ToString"/> writes it, inner exceptions and stack traces included, but
    /// without any message.
    /// </summary>
    internal static string DescribeWithoutMessages(Exception exception)
    {
        var builder = new StringBuilder();
        Append(builder, exception);
        return builder.ToString();

        static void Append(StringBuilder builder, Exception exception)
        {
            builder.Append(exception.GetType().FullName);

            if (exception is AggregateException aggregate)
            {
                for (var i = 0; i < aggregate.InnerExceptions.Count; i++)
                {
                    builder.Append(" ---> (Inner Exception #").Append(i).Append(") ");
                    Append(builder, aggregate.InnerExceptions[i]);
                    builder.AppendLine().Append("   --- End of inner exception stack trace ---");
                }
            }
            else if (exception.InnerException is { } inner)
            {
                builder.Append(" ---> ");
                Append(builder, inner);
                builder.AppendLine().Append("   --- End of inner exception stack trace ---");
            }

            if (exception.StackTrace is { } stackTrace)
            {
                builder.AppendLine().Append(stackTrace);
            }
        }
    }

    private static Activity? StartActivity(OperationNames names, RepositoryKind kind, Type repositoryType, Type aggregateType)
    {
        var activity = ActivitySource.StartActivity(names.SpanName, ActivityKind.Internal);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(OperationTag, names.Operation);
            activity.SetTag(RepositoryKindTag, GetKindName(kind));
            activity.SetTag(RepositoryTypeTag, TypeNames.GetFullName(repositoryType));
            activity.SetTag(AggregateTypeTag, TypeNames.GetFullName(aggregateType));
        }

        return activity;
    }

    private static Activity? StartSave(Type dbContextType)
    {
        var name = SaveSpanNames.GetOrAdd(dbContextType, static type => "SaveChanges " + TypeNames.GetDisplayName(type));
        var activity = ActivitySource.StartActivity(name, ActivityKind.Internal);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(DbContextTypeTag, TypeNames.GetFullName(dbContextType));
        }

        return activity;
    }

    private static void RecordOperationDuration(
        OperationNames names,
        RepositoryKind kind,
        Type repositoryType,
        Type aggregateType,
        long startTimestamp,
        Exception? exception)
    {
        if (!OperationDuration.Enabled)
        {
            return;
        }

        var tags = new TagList
        {
            { OperationTag, names.Operation },
            { RepositoryKindTag, GetKindName(kind) },
            { RepositoryTypeTag, TypeNames.GetFullName(repositoryType) },
            { AggregateTypeTag, TypeNames.GetFullName(aggregateType) },
        };

        if (exception is not null)
        {
            tags.Add(ErrorTypeTag, exception.GetType().FullName);
        }

        OperationDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
    }

    private static void RecordSaveDuration(Type dbContextType, long startTimestamp, Exception? exception)
    {
        if (!SaveDuration.Enabled)
        {
            return;
        }

        var tags = new TagList { { DbContextTypeTag, TypeNames.GetFullName(dbContextType) } };

        if (exception is not null)
        {
            tags.Add(ErrorTypeTag, exception.GetType().FullName);
        }

        SaveDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, tags);
    }

    private static string GetKindName(RepositoryKind kind) => kind == RepositoryKind.Write ? "Write" : "Read";

    /// <summary>
    /// The operation name (the method without its <c>Async</c> suffix) and the span name of a repository method,
    /// computed once per method and repository.
    /// </summary>
    internal sealed record OperationNames(string Operation, string SpanName)
    {
        public static OperationNames Of(string method, Type repositoryType)
        {
            var operation = method.Length > "Async".Length && method.EndsWith("Async", StringComparison.Ordinal)
                ? method[..^"Async".Length]
                : method;

            return new OperationNames(operation, operation + " " + TypeNames.GetDisplayName(repositoryType));
        }
    }
}
