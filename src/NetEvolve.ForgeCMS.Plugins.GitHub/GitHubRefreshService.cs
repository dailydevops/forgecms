namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;

/// <summary>
/// The hosted service that fetches the figures of the allow-listed repositories: first fetch shortly after the start,
/// then every 6 hours; a failed repository is retried after 1, 5 and 15 minutes, then the 6-hour rhythm resumes.
/// After a fetch that changed figures the cached pages are dropped.
/// </summary>
internal sealed partial class GitHubRefreshService : BackgroundService
{
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    private static readonly TimeSpan[] Retries =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
    ];

    private readonly IReadOnlyList<string> _repositories;
    private readonly GitHubClient _client;
    private readonly GitHubSnapshot _snapshot;
    private readonly GitHubDiagnostics _diagnostics;
    private readonly ISiteCacheInvalidator _invalidator;
    private readonly ILogger<GitHubRefreshService> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    internal GitHubRefreshService(
        IReadOnlyList<string> repositories,
        GitHubClient client,
        GitHubSnapshot snapshot,
        GitHubDiagnostics diagnostics,
        ISiteCacheInvalidator invalidator,
        ILogger<GitHubRefreshService> logger,
        Func<TimeSpan, CancellationToken, Task> delay
    )
    {
        _repositories = repositories;
        _client = client;
        _snapshot = snapshot;
        _diagnostics = diagnostics;
        _invalidator = invalidator;
        _logger = logger;
        _delay = delay;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => RunAsync(stoppingToken);

    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var pending = _repositories;
            var attempt = 0;
            var wait = InitialDelay;
            while (!cancellationToken.IsCancellationRequested)
            {
                await _delay(wait, cancellationToken).ConfigureAwait(false);
                var failed = await FetchAsync(pending, cancellationToken).ConfigureAwait(false);
                if (failed.Count > 0 && attempt < Retries.Length)
                {
                    pending = failed;
                    wait = Retries[attempt++];
                    continue;
                }

                ReportFailing(failed, cancellationToken);

                pending = _repositories;
                attempt = 0;
                wait = Interval;
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Fetches the given names once; returns those that failed. Changed figures drop the cached pages.</summary>
    internal async Task<IReadOnlyList<string>> FetchAsync(
        IReadOnlyList<string> names,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var failed = new List<string>();
        var changed = false;
        foreach (var name in names)
        {
            // Nothing may leave the round: an exception would end the service and with it the host. Only the type is
            // logged, because the text of an unexpected exception may contain the token.
            try
            {
                var result = await _client.FetchAsync(name, cancellationToken).ConfigureAwait(false);
                if (result.Figures is null)
                {
                    LogFailed(_logger, name, result.Reason);
                    failed.Add(name);
                    continue;
                }

                _diagnostics.FetchFailedFor(name, failing: false);
                changed |= _snapshot.Set(name, result.Figures);
            }
            catch (Exception ex) when (IsNotTheStop(ex, cancellationToken))
            {
                LogFailed(_logger, name, ex.GetType().Name);
                failed.Add(name);
            }
        }

        if (changed)
        {
            try
            {
                await _invalidator.InvalidateAllAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsNotTheStop(ex, cancellationToken))
            {
                LogInvalidateFailed(_logger, ex);
            }
        }

        return failed;
    }

    private void ReportFailing(IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            foreach (var name in names)
            {
                _diagnostics.FetchFailedFor(name, failing: true);
            }
        }
        catch (Exception ex) when (IsNotTheStop(ex, cancellationToken))
        {
            LogReportFailed(_logger, ex);
        }
    }

    private static bool IsNotTheStop(Exception exception, CancellationToken cancellationToken) =>
        exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The GitHub figures of '{Repository}' could not be fetched ({Reason})."
    )]
    private static partial void LogFailed(ILogger logger, string repository, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dropping the cached pages after new GitHub figures failed.")]
    private static partial void LogInvalidateFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reporting the failed GitHub fetches failed.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
