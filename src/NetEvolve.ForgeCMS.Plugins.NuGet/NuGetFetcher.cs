namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;

/// <summary>
/// The background service that fetches the figures of the listed packages: shortly after the start, then every
/// 6 hours. A package that fails is tried again after 1, 5 and 15 minutes, then the 6-hour rhythm resumes. After a
/// round that changed figures it drops the cached pages. Nothing here ever runs inside a visitor's request.
/// </summary>
internal sealed partial class NuGetFetcher(
    NuGetClient client,
    NuGetPackageIds ids,
    NuGetSnapshot snapshot,
    NuGetDiagnostics diagnostics,
    ISiteCacheInvalidator invalidator,
    TimeProvider time,
    ILogger<NuGetFetcher> logger
) : BackgroundService
{
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    internal static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        try
        {
            await Task.Delay(InitialDelay, time, stoppingToken).ConfigureAwait(false);
            while (true)
            {
                var pending = await RoundAsync([.. ids.Ordered], stoppingToken).ConfigureAwait(false);
                for (var attempt = 0; attempt < RetryDelays.Length && pending.Count > 0; attempt++)
                {
                    await Task.Delay(RetryDelays[attempt], time, stoppingToken).ConfigureAwait(false);
                    pending = await RoundAsync(pending, stoppingToken).ConfigureAwait(false);
                }

                // Still failing after the retries: report it (and keep reporting until it works again).
                Report(pending, stoppingToken);
                await Task.Delay(Interval, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host stops; not an error.
        }
    }

    /// <summary>Fetches the given ids once and returns those that failed.</summary>
    private async Task<List<string>> RoundAsync(List<string> pending, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var failed = new List<string>();
        var changed = false;
        foreach (var id in pending)
        {
            // Nothing may leave the round: an exception would end the service and with it the host.
            try
            {
                var result = await client.FetchAsync(id, ct).ConfigureAwait(false);
                if (result.Figures is { } figures)
                {
                    changed |= snapshot.Update(id, figures);
                }
                else
                {
                    LogFailed(logger, id, result.Failure);
                    failed.Add(id);
                }
            }
            catch (Exception ex) when (IsNotTheStop(ex, ct))
            {
                LogFailed(logger, id, ex.GetType().Name);
                failed.Add(id);
            }
        }

        if (changed)
        {
            try
            {
                await invalidator.InvalidateAllAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsNotTheStop(ex, ct))
            {
                LogInvalidateFailed(logger, ex);
            }
        }

        return failed;
    }

    private void Report(List<string> pending, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            diagnostics.FetchFailed(pending);
        }
        catch (Exception ex) when (IsNotTheStop(ex, ct))
        {
            LogReportFailed(logger, ex);
        }
    }

    private static bool IsNotTheStop(Exception exception, CancellationToken ct) =>
        exception is not OperationCanceledException || !ct.IsCancellationRequested;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Fetching the figures of the NuGet package '{PackageId}' failed: {Reason}"
    )]
    private static partial void LogFailed(ILogger logger, string packageId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dropping the cached pages after new NuGet figures failed.")]
    private static partial void LogInvalidateFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reporting the failed NuGet fetches failed.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
