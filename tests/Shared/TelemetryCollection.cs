namespace Arcanic.Repository.TestSupport;

/// <summary>
/// The test collection of every test class that listens to the library's telemetry.
/// </summary>
/// <remarks>
/// The activity source and meter are process-wide: a listener attached by one test sees the calls of every test running
/// at the same time, and switches on the traced path for them. This collection runs on its own, after the parallel
/// ones, so a telemetry test sees only its own calls, and a test asserting that nothing is recorded can rely on it.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TelemetryCollection
{
    public const string Name = "Telemetry";
}
