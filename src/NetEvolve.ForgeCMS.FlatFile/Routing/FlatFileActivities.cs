namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using System.Diagnostics;
using Microsoft.Extensions.Logging;

/// <summary>
/// The <see cref="ActivitySource"/> of the FlatFile project (experimental until 1.0). It lives next to the core source under
/// its own name, because this project does not know the core. The only attribute is <c>outcome</c> (success or failure);
/// a failed build has the error status without text. Nothing here throws into the build: a failing listener is logged
/// once. Sampling belongs to the host.
/// </summary>
internal sealed partial class FlatFileActivities : IDisposable
{
    internal const string SourceName = "NetEvolve.ForgeCMS.FlatFile";
    private const string RouteIndexBuild = "forgecms.route.index.build";

    private readonly ActivitySource _source;
    private readonly ILogger<FlatFileActivities> _logger;
    private int _failed;

    public FlatFileActivities(ActivitySourceFactory factory, ILogger<FlatFileActivities> logger)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _source = factory.Create(
            new ActivitySourceOptions(SourceName)
            {
                Version = typeof(FlatFileActivities).Assembly.GetName().Version?.ToString(),
            }
        );
    }

    public void Dispose() => _source.Dispose();

    /// <summary>Starts the span of a route index build as a root, or returns <see langword="null"/> when nobody listens.</summary>
    internal Activity? BeginBuild()
    {
        if (!_source.HasListeners())
        {
            return null;
        }

        var current = Activity.Current;
        try
        {
            // A default parent context means "use Activity.Current"; a build is a root and is never a child of the caller.
            Activity.Current = null;
            return _source.StartActivity(
                RouteIndexBuild,
                ActivityKind.Internal,
                default(ActivityContext),
                tags: null,
                links: null,
                startTime: default
            );
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(ex);
            return null;
        }
        finally
        {
            // The build runs in the caller's context; the span is not current while it runs.
            Activity.Current = current;
        }
    }

    /// <summary>Ends the span with the outcome; a listener that fails never fails the build.</summary>
    internal void EndBuild(Activity? activity, bool succeeded)
    {
        if (activity is null)
        {
            return;
        }

        var current = Activity.Current;
        try
        {
            if (activity.IsAllDataRequested)
            {
                _ = activity.SetTag("outcome", succeeded ? "success" : "failure");
                if (!succeeded)
                {
                    _ = activity.SetStatus(ActivityStatusCode.Error);
                }
            }

            activity.Stop();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Failed(ex);
        }
        finally
        {
            Activity.Current = current;
        }
    }

    // One warning for the lifetime, so a broken listener cannot flood the log.
    private void Failed(Exception ex)
    {
        if (Interlocked.Exchange(ref _failed, 1) != 0)
        {
            return;
        }

        try
        {
            LogFailed(_logger, ex);
        }
        catch (Exception log) when (log is not OutOfMemoryException)
        {
            // A logger that fails must not break the build either.
            _ = log;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A trace listener failed while a route index build span was handled; the span is dropped."
    )]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
