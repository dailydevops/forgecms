namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.StaticOnDemand;

/// <summary>
/// Drops all rendered pages for a plugin or after variant generation. Leading and trailing coalescing with a fixed lock time: the first call clears at
/// once, calls inside the lock time cause exactly one more clear at its end. No hosted service; the timer belongs to the
/// service and is disposed with it.
/// </summary>
internal sealed partial class SiteCacheInvalidator(
    StaticPageStore store,
    HybridCache cache,
    TimeProvider time,
    ILogger<SiteCacheInvalidator> logger
) : ISiteCacheInvalidator, IDisposable
{
    internal static readonly TimeSpan LockTime = TimeSpan.FromSeconds(60);

    private readonly object _gate = new();
    private ITimer? _timer;
    private int _merged;
    private bool _disposed;

    public Task InvalidateAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_disposed)
            {
                return Task.CompletedTask;
            }

            if (_timer is not null)
            {
                _merged++;
                return Task.CompletedTask;
            }

            _timer = time.CreateTimer(OnTimer, null, LockTime, Timeout.InfiniteTimeSpan);
        }

        return ClearAsync(1, CancellationToken.None);
    }

    private void OnTimer(object? state)
    {
        int merged;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            merged = _merged;
            _merged = 0;
            if (merged == 0)
            {
                // Quiet for a whole lock time: the next call clears at once again.
                _timer?.Dispose();
                _timer = null;
                return;
            }

            // The delayed clear starts a new lock time, so the rate stays bounded.
            _ = _timer?.Change(LockTime, Timeout.InfiniteTimeSpan);
        }

        _ = ClearAsync(merged, CancellationToken.None);
    }

    private async Task ClearAsync(int merged, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            // Store first: a page read from a not yet deleted file cannot get into the cache afterwards.
            store.Clear();
            await cache.RemoveByTagAsync(PageCacheKeys.All, ct).ConfigureAwait(false);
            LogCleared(logger, merged);
        }
        catch (Exception ex)
        {
            LogFailure(logger, ex);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The page cache and the stored pages were cleared ({MergedCalls} merged calls)."
    )]
    private static partial void LogCleared(ILogger logger, int mergedCalls);

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache could not be cleared.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
