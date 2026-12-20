namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using System.Diagnostics;
using System.Diagnostics.Metrics;

/// <summary>
/// The meter of the FlatFile project (experimental until 1.0). It lives next to the core meter under its own name,
/// because this project does not know the core. The only tag is the outcome, from the fixed set success and failure.
/// </summary>
internal sealed class FlatFileMeters : IDisposable
{
    internal const string MeterName = "NetEvolve.ForgeCMS.FlatFile";

    private readonly Meter _meter;
    private readonly Histogram<double> _routeIndexBuild;

    public FlatFileMeters(IMeterFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _meter = factory.Create(MeterName, typeof(FlatFileMeters).Assembly.GetName().Version?.ToString());
        _routeIndexBuild = _meter.CreateHistogram(
            "forgecms.route.index.build.duration",
            "s",
            "Duration of a build of the route index.",
            tags: null,
            new InstrumentAdvice<double>
            {
                HistogramBucketBoundaries = [0.001, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60],
            }
        );
    }

    public void Dispose() => _meter.Dispose();

    /// <summary>Returns a timestamp, or 0 when nobody listens.</summary>
    internal long Begin() => _routeIndexBuild.Enabled ? Stopwatch.GetTimestamp() : 0;

    /// <summary>Records the build; a listener that fails never fails the build.</summary>
    internal void End(long started, bool succeeded)
    {
        if (started == 0)
        {
            return;
        }

        try
        {
            _routeIndexBuild.Record(
                Stopwatch.GetElapsedTime(started).TotalSeconds,
                new KeyValuePair<string, object?>("outcome", succeeded ? "success" : "failure")
            );
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The measured path never sees a listener's failure. No log here: it would repeat on every build.
            _ = ex;
        }
    }
}
