using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Arcanic.Repository.Diagnostics;

namespace Arcanic.Repository.TestSupport;

/// <summary>
/// Collects the spans and duration measurements Arcanic Repository emits while it is alive.
/// </summary>
/// <remarks>
/// The library's activity source and meter are static, so a listener sees every call of the process. Test classes that
/// use this collector belong to <see cref="TelemetryCollection"/>, which runs on its own.
/// </remarks>
public sealed class TelemetryCollector : IDisposable
{
    private readonly ActivityListener _activityListener;
    private readonly MeterListener _meterListener;
    private readonly ConcurrentQueue<Activity> _activities = new();
    private readonly ConcurrentQueue<DurationMeasurement> _measurements = new();

    public TelemetryCollector()
    {
        _activityListener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name is ArcanicRepositoryDiagnostics.ActivitySourceName or ArcanicRepositoryDiagnostics.SqlActivitySourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _activities.Enqueue,
        };
        ActivitySource.AddActivityListener(_activityListener);

        _meterListener = new MeterListener
        {
            InstrumentPublished = static (instrument, listener) =>
            {
                if (instrument.Meter.Name == ArcanicRepositoryDiagnostics.MeterName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        _meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            var tagDictionary = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                tagDictionary[tag.Key] = tag.Value;
            }

            _measurements.Enqueue(new DurationMeasurement(instrument.Name, value, tagDictionary));
        });
        _meterListener.Start();
    }

    /// <summary>Spans that stopped while the collector was alive, in the order they stopped.</summary>
    public IReadOnlyList<Activity> Activities => _activities.ToList();

    /// <summary>The single span named <paramref name="name"/>.</summary>
    public Activity Span(string name) => Activities.Single(activity => activity.DisplayName == name);

    /// <summary>Measurements of the histogram named <paramref name="metricName"/>.</summary>
    public IReadOnlyList<DurationMeasurement> Measurements(string metricName) =>
        _measurements.Where(measurement => measurement.MetricName == metricName).ToList();

    public void Dispose()
    {
        _activityListener.Dispose();
        _meterListener.Dispose();
    }

    public sealed record DurationMeasurement(string MetricName, double Value, IReadOnlyDictionary<string, object?> Tags);
}
