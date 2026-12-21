namespace NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;

using System.Diagnostics;

/// <summary>
/// A plain <see cref="ActivityListener"/> that hears only the ForgeCMS sources of one <see cref="ActivitySourceFactory"/> (the
/// test's own), so parallel tests never disturb each other. <c>extraSourceNames</c> are heard too (a request-like parent made by the test, or the ASP.NET Core request activity).
/// With <c>throwing</c> every start and stop callback throws, to test that a broken listener changes nothing.
/// </summary>
public sealed class ActivityCollector : IDisposable
{
    private readonly ActivityListener _listener;
    private readonly Lock _gate = new();
    private readonly List<RecordedActivity> _all = [];

    public ActivityCollector(
        ActivitySourceFactory factory,
        bool throwing = false,
        params IReadOnlyCollection<string> extraSourceNames
    )
    {
        ArgumentNullException.ThrowIfNull(factory);
        _listener = new ActivityListener
        {
            ShouldListenTo = source =>
                extraSourceNames.Contains(source.Name)
                || (
                    ReferenceEquals(source.Scope, factory)
                    && source.Name.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal)
                ),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = _ =>
            {
                if (throwing)
                {
                    throw new InvalidOperationException("synthetic listener failure");
                }
            },
            ActivityStopped = activity =>
            {
                if (throwing)
                {
                    throw new InvalidOperationException("synthetic listener failure");
                }

                var tags = activity.TagObjects.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);
                lock (_gate)
                {
                    _all.Add(
                        new RecordedActivity(
                            activity.Source.Name,
                            activity.Source.Version,
                            activity.OperationName,
                            activity.Kind,
                            activity.Status,
                            activity.StatusDescription,
                            activity.TraceId.ToString(),
                            activity.SpanId.ToString(),
                            activity.ParentSpanId == default ? null : activity.ParentSpanId.ToString(),
                            activity.StartTimeUtc,
                            activity.Duration,
                            tags,
                            activity.Events.Count()
                        )
                    );
                }
            },
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public IReadOnlyList<RecordedActivity> Activities
    {
        get
        {
            lock (_gate)
            {
                return [.. _all];
            }
        }
    }

    /// <summary>
    /// Waits (polling every 10 ms, no fixed sleep) until <paramref name="condition"/> holds for the recorded activities. A span is
    /// recorded only when it stops, and a host can return its response before it has stopped its own request span.
    /// Fails with a <see cref="TimeoutException"/> naming <paramref name="missing"/> when the deadline (default 5 s) passes.
    /// </summary>
    public async Task WaitForAsync(
        Func<IReadOnlyList<RecordedActivity>, bool> condition,
        string missing,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(condition);
        var started = TimeProvider.System.GetTimestamp();
        var limit = timeout ?? TimeSpan.FromSeconds(5);
        while (!condition(Activities))
        {
            if (TimeProvider.System.GetElapsedTime(started) >= limit)
            {
                throw new TimeoutException($"Timed out after {limit} waiting for {missing}.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }

    public IReadOnlyList<RecordedActivity> Of(string name) => [.. Activities.Where(a => a.Name == name)];

    public void Dispose() => _listener.Dispose();
}
