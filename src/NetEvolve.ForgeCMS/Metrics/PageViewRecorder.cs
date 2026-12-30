namespace NetEvolve.ForgeCMS.Metrics;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Counts page views and searches. The request path only increments a counter in memory and never throws; the pending counters are
/// handed to the store by <see cref="FlushAsync"/> (every minute and at host stop). A flush that fails keeps the counters
/// for the next one. Nothing but the address key and the two daily search numbers is kept: no request, query string, IP address or identifier.
/// </summary>
internal sealed partial class PageViewRecorder(IMetricsStore store, TimeProvider time, ILogger<PageViewRecorder> logger)
    : IDisposable
{
    private sealed class Pending
    {
        public readonly Dictionary<string, long> Views = new(StringComparer.Ordinal);
        public long Collective;
        public long Searches;
        public long SearchesWithoutResults;
    }

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _flushing = new(1, 1);
    private Dictionary<DateOnly, Pending> _pending = [];

    public void Dispose() => _flushing.Dispose();

    /// <summary>Counts one view of the address the route index confirmed. An address that is no valid key goes to the collective row.</summary>
    internal void Record(string? address)
    {
        if (address is null)
        {
            return;
        }

        try
        {
            var day = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            lock (_gate)
            {
                Count(_pending, day, address, 1);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Counting must never reach the request.
            LogRecordFailed(logger, ex.GetType().Name);
        }
    }

    /// <summary>
    /// Counts one search (and, when <paramref name="withoutResults"/>, one without results) for the UTC day. Only the two
    /// numbers are kept; the caller never hands over the query.
    /// </summary>
    internal void RecordSearch(bool withoutResults)
    {
        try
        {
            var day = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            lock (_gate)
            {
                var entry = Entry(_pending, day);
                entry.Searches++;
                if (withoutResults)
                {
                    entry.SearchesWithoutResults++;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Counting must never reach the request.
            LogRecordFailed(logger, ex.GetType().Name);
        }
    }

    private static Pending Entry(Dictionary<DateOnly, Pending> pending, DateOnly day)
    {
        if (!pending.TryGetValue(day, out var entry))
        {
            entry = new Pending();
            pending[day] = entry;
        }

        return entry;
    }

    private static void Count(Dictionary<DateOnly, Pending> pending, DateOnly day, string key, long delta)
    {
        var entry = Entry(pending, day);

        // The pending set is bounded like the store: the rest of a day is counted in the collective row.
        if (
            !MetricsLimits.IsValidKey(key)
            || (!entry.Views.ContainsKey(key) && entry.Views.Count >= MetricsLimits.MaxKeysPerDay)
        )
        {
            entry.Collective += delta;
        }
        else
        {
            entry.Views[key] = entry.Views.GetValueOrDefault(key) + delta;
        }
    }

    /// <summary>Hands the pending counters to the store. Returns <see langword="false"/> when the store failed; the counters are kept.</summary>
    internal async Task<bool> FlushAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _flushing.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The container was disposed before the host stopped: flush without the serialization, it is safe without.
            return await FlushCoreAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await FlushCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                _ = _flushing.Release();
            }
            catch (ObjectDisposedException)
            {
                // The container disposed the recorder while this flush ran; the counters are stored, nothing is left to release.
            }
        }
    }

    private async Task<bool> FlushCoreAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<DateOnly, Pending> taken;
        lock (_gate)
        {
            if (_pending.Count == 0)
            {
                return true;
            }

            taken = _pending;
            _pending = [];
        }

        var days = taken.OrderBy(d => d.Key).ToList();
        for (var i = 0; i < days.Count; i++)
        {
            var (day, entry) = days[i];
            try
            {
                var batch = new MetricsBatch(day, entry.Views, entry.Searches, entry.SearchesWithoutResults);
                if (store is IMetricsCollectiveStore collective)
                {
                    await collective.AddAsync(batch, entry.Collective, cancellationToken).ConfigureAwait(false);
                }
                else if (entry.Views.Count > 0 || entry.Searches > 0)
                {
                    // A host store cannot take the collective row; those views are not stored.
                    await store.AddAsync(batch, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                KeepAgain(days.Skip(i));
                // Never an address or a count: only the kind of failure.
                LogFlushFailed(logger, ex.GetType().Name);
                return false;
            }
        }

        return true;
    }

    private void KeepAgain(IEnumerable<KeyValuePair<DateOnly, Pending>> days)
    {
        lock (_gate)
        {
            foreach (var (day, entry) in days)
            {
                foreach (var (key, count) in entry.Views)
                {
                    Count(_pending, day, key, count);
                }

                if (entry.Collective > 0)
                {
                    Count(_pending, day, MetricsLimits.CollectiveKey, entry.Collective);
                }

                if (entry.Searches > 0)
                {
                    var again = Entry(_pending, day);
                    again.Searches += entry.Searches;
                    again.SearchesWithoutResults += entry.SearchesWithoutResults;
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A page view or search could not be counted ({Reason}).")]
    private static partial void LogRecordFailed(ILogger logger, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The page view and search counters could not be stored ({Reason}); they are kept and stored with the next attempt."
    )]
    private static partial void LogFlushFailed(ILogger logger, string reason);
}
