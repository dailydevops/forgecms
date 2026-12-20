namespace NetEvolve.ForgeCMS.Metrics;

using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>
/// The <see cref="Meter"/> of the core (experimental until 1.0: names and tags may change). Every tag value comes from a
/// fixed set (see <see cref="Tags"/>); no path, address, language, search text, host, user, status code or exception
/// text is ever a tag. Each record call checks <c>Enabled</c> before it takes a time or builds a tag, and never throws
/// into the measured path: a failing listener is logged once per instrument kind.
/// </summary>
internal sealed partial class ForgeCmsMeters : IDisposable
{
    internal const string MeterName = "NetEvolve.ForgeCMS";

    /// <summary>The fixed tag keys and values; a test checks every observed value against these sets.</summary>
    internal static class Tags
    {
        internal const string Outcome = "outcome";
        internal const string Success = "success";
        internal const string Failure = "failure";
        internal static readonly string[] Outcomes = [Success, Failure];

        internal const string Result = "result";
        internal const string Hit = "hit";
        internal const string Miss = "miss";
        internal const string Bypass = "bypass";
        internal const string Error = "error";
        internal static readonly string[] CacheResults = [Hit, Miss, Bypass, Error];
        internal static readonly string[] StaticResults = [Hit, Miss, Bypass];

        internal const string Target = "target";
        internal static readonly string[] Targets =
        [
            "content",
            "term",
            "term_overview",
            "overview",
            "author",
            "author_overview",
            "search",
            "not_found",
            "document",
            "other",
        ];

        internal static string TargetOf(RenderTarget target) =>
            target switch
            {
                ContentTarget => "content",
                TermTarget => "term",
                TermOverviewTarget => "term_overview",
                OverviewTarget => "overview",
                AuthorTarget => "author",
                AuthorOverviewTarget => "author_overview",
                SearchTarget => "search",
                NotFoundTarget => "not_found",
                DocumentTarget => "document",
                _ => "other",
            };
    }

    private readonly Meter _meter;
    private readonly Histogram<double> _searchBuild;
    private readonly Counter<long> _searchUpdates;
    private readonly Histogram<double> _markdown;
    private readonly Histogram<double> _render;
    private readonly Counter<long> _renderErrors;
    private readonly Counter<long> _cache;
    private readonly Counter<long> _static;
    private readonly ILogger<ForgeCmsMeters> _logger;
    private int _failedKinds;

    public ForgeCmsMeters(IMeterFactory factory, ILogger<ForgeCmsMeters> logger)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _meter = factory.Create(MeterName, typeof(ForgeCmsMeters).Assembly.GetName().Version?.ToString());
        var meter = _meter;
        // Second-scale buckets: a build or a render takes milliseconds to minutes, not the default 0..10 spread.
        var advice = new InstrumentAdvice<double>
        {
            HistogramBucketBoundaries = [0.001, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60],
        };
        _searchBuild = meter.CreateHistogram(
            "forgecms.search.index.build.duration",
            "s",
            "Duration of a full search index build.",
            tags: null,
            advice
        );
        _searchUpdates = meter.CreateCounter<long>(
            "forgecms.search.index.updates",
            "{item}",
            "Items updated in the search index outside a full build."
        );
        _markdown = meter.CreateHistogram(
            "forgecms.markdown.parse.duration",
            "s",
            "Duration of one Markdown parse and render.",
            tags: null,
            advice
        );
        _render = meter.CreateHistogram(
            "forgecms.page.render.duration",
            "s",
            "Duration of one page render.",
            tags: null,
            advice
        );
        _renderErrors = meter.CreateCounter<long>(
            "forgecms.page.render.errors",
            "{error}",
            "Page renders that failed."
        );
        _cache = meter.CreateCounter<long>(
            "forgecms.page.cache.requests",
            "{request}",
            "Page cache requests by result (hit, miss, bypass, error)."
        );
        _static = meter.CreateCounter<long>(
            "forgecms.static.requests",
            "{request}",
            "Static-on-demand requests by result (hit, miss, bypass)."
        );
    }

    /// <summary>Releases the meter (a meter of a factory is owned by the factory; this is a no-op for it).</summary>
    public void Dispose() => _meter.Dispose();

    /// <summary>Returns a timestamp, or 0 when nobody listens (nothing is measured then).</summary>
    internal long BeginRender() => _render.Enabled || _renderErrors.Enabled ? Stopwatch.GetTimestamp() : 0;

    internal void EndRender(long started, RenderTarget target, bool succeeded)
    {
        if (started == 0)
        {
            return;
        }

        try
        {
            var kind = Tags.TargetOf(target);
            _render.Record(
                Stopwatch.GetElapsedTime(started).TotalSeconds,
                new(Tags.Target, kind),
                new(Tags.Outcome, succeeded ? Tags.Success : Tags.Failure)
            );
            if (!succeeded)
            {
                _renderErrors.Add(1, new KeyValuePair<string, object?>(Tags.Target, kind));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(1, "page render", ex);
        }
    }

    internal long BeginMarkdown() => _markdown.Enabled ? Stopwatch.GetTimestamp() : 0;

    internal void EndMarkdown(long started)
    {
        if (started == 0)
        {
            return;
        }

        try
        {
            _markdown.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(2, "markdown parse", ex);
        }
    }

    internal void CacheRequest(string result)
    {
        if (!_cache.Enabled)
        {
            return;
        }

        try
        {
            _cache.Add(1, new KeyValuePair<string, object?>(Tags.Result, result));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(4, "page cache", ex);
        }
    }

    internal void StaticRequest(string result)
    {
        if (!_static.Enabled)
        {
            return;
        }

        try
        {
            _static.Add(1, new KeyValuePair<string, object?>(Tags.Result, result));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(8, "static-on-demand", ex);
        }
    }

    internal void SearchBuild(TimeSpan duration, bool succeeded)
    {
        if (!_searchBuild.Enabled)
        {
            return;
        }

        try
        {
            _searchBuild.Record(
                duration.TotalSeconds,
                new KeyValuePair<string, object?>(Tags.Outcome, succeeded ? Tags.Success : Tags.Failure)
            );
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(16, "search index build", ex);
        }
    }

    internal void SearchUpdates(int count)
    {
        if (!_searchUpdates.Enabled)
        {
            return;
        }

        try
        {
            _searchUpdates.Add(count);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(32, "search index updates", ex);
        }
    }

    // One warning per instrument kind, so a broken listener cannot flood the log.
    private void Failed(int kind, string name, Exception ex)
    {
        if ((Interlocked.Or(ref _failedKinds, kind) & kind) != 0)
        {
            return;
        }

        try
        {
            LogRecordFailed(_logger, name, ex);
        }
        catch (Exception log) when (log is not OutOfMemoryException)
        {
            // A logger that fails must not break the measured path either.
            _ = log;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A metrics listener failed while recording '{Instrument}'; the measurement is dropped."
    )]
    private static partial void LogRecordFailed(ILogger logger, string instrument, Exception exception);
}
