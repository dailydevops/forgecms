namespace NetEvolve.ForgeCMS.Telemetry;

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Metrics;

/// <summary>
/// The <see cref="ActivitySource"/> of the core (experimental until 1.0: names and tags may change). All spans are
/// <see cref="ActivityKind.Internal"/>. The only attributes are <c>target</c>, <c>outcome</c> and <c>result</c> from the
/// fixed sets of <see cref="ForgeCmsMeters.Tags"/>; no count, address, search text, user, host, status text or exception
/// text is ever an attribute or a status description. <see cref="Start"/> checks for listeners before anything is
/// created, attributes are set only when the activity records data, and nothing here ever throws into the measured
/// path: a failing listener is logged once per kind. Sampling belongs to the host; the core never samples.
/// </summary>
internal sealed partial class ForgeCmsActivities : IDisposable
{
    internal const string SourceName = "NetEvolve.ForgeCMS";

    /// <summary>The span names.</summary>
    internal static class Spans
    {
        internal const string PageRender = "forgecms.page.render";
        internal const string MarkdownParse = "forgecms.markdown.parse";
        internal const string PageCache = "forgecms.page.cache";
        internal const string StaticRequest = "forgecms.static.request";
        internal const string SearchIndexBuild = "forgecms.search.index.build";
    }

    private readonly ActivitySource _source;
    private readonly ILogger<ForgeCmsActivities> _logger;
    private int _failedKinds;

    public ForgeCmsActivities(ActivitySourceFactory factory, ILogger<ForgeCmsActivities> logger)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _source = factory.Create(
            new ActivitySourceOptions(SourceName)
            {
                Version = typeof(ForgeCmsActivities).Assembly.GetName().Version?.ToString(),
            }
        );
    }

    public void Dispose() => _source.Dispose();

    /// <summary>
    /// Starts a span as a child of <see cref="Activity.Current"/>, or returns <see langword="null"/> when nobody listens
    /// (or the sampler drops it).
    /// </summary>
    internal Activity? Start(string name)
    {
        if (!_source.HasListeners())
        {
            return null;
        }

        var current = Activity.Current;
        try
        {
            return _source.StartActivity(name, ActivityKind.Internal);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A listener that threw must not leave a half-started span as the parent of the next one.
            Activity.Current = current;
            Failed(1, "start", ex);
            return null;
        }
    }

    /// <summary>
    /// Records a finished piece of work as a root span (never a child of <see cref="Activity.Current"/>) whose start time
    /// lies <paramref name="duration"/> in the past, with <c>outcome</c> and, for a failure, the error status.
    /// </summary>
    internal void RecordRoot(string name, TimeSpan duration, bool succeeded)
    {
        if (!_source.HasListeners())
        {
            return;
        }

        var current = Activity.Current;
        try
        {
            // A default parent context means "use Activity.Current"; a root needs none.
            Activity.Current = null;
            Stop(
                _source.StartActivity(
                    name,
                    ActivityKind.Internal,
                    default(ActivityContext),
                    tags: null,
                    links: null,
                    startTime: DateTimeOffset.UtcNow - duration
                ),
                outcome: succeeded ? ForgeCmsMeters.Tags.Success : ForgeCmsMeters.Tags.Failure,
                error: !succeeded
            );
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(1, "start", ex);
        }
        finally
        {
            Activity.Current = current;
        }
    }

    /// <summary>Sets the fixed attributes (only those given), the error status (without text) and ends the span.</summary>
    internal void Stop(
        Activity? activity,
        string? target = null,
        string? outcome = null,
        string? result = null,
        bool error = false
    )
    {
        if (activity is null)
        {
            return;
        }

        var parent = activity.Parent;
        try
        {
            if (activity.IsAllDataRequested)
            {
                SetTag(activity, ForgeCmsMeters.Tags.Target, target);
                SetTag(activity, ForgeCmsMeters.Tags.Outcome, outcome);
                SetTag(activity, ForgeCmsMeters.Tags.Result, result);
                if (error)
                {
                    _ = activity.SetStatus(ActivityStatusCode.Error);
                }
            }

            activity.Stop();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Activity.Current = parent;
            Failed(2, "stop", ex);
        }
    }

    private static void SetTag(Activity activity, string key, string? value)
    {
        if (value is not null)
        {
            _ = activity.SetTag(key, value);
        }
    }

    // One warning per kind, so a broken listener cannot flood the log.
    private void Failed(int kind, string phase, Exception ex)
    {
        if ((Interlocked.Or(ref _failedKinds, kind) & kind) != 0)
        {
            return;
        }

        try
        {
            LogFailed(_logger, phase, ex);
        }
        catch (Exception log) when (log is not OutOfMemoryException)
        {
            // A logger that fails must not break the measured path either.
            _ = log;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A trace listener failed while a span was handled ({Phase}); the span is dropped."
    )]
    private static partial void LogFailed(ILogger logger, string phase, Exception exception);
}
