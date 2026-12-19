namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Keeps daily counters: page views per confirmed page address, the number of searches and the number of searches
/// without results. A store keeps aggregated counters only: no IP address, cookie, identifier, referrer, user agent or
/// search text, and no single request. The contract has no file or path concept and no clock: the caller passes the day in.
/// </summary>
public interface IMetricsStore
{
    /// <summary>
    /// Adds the deltas of a batch to the counters of its day. Adding is atomic per key, commutative (the order of
    /// batches does not change the sums) and all-or-nothing: an invalid batch changes nothing. A counter saturates at
    /// <see cref="long.MaxValue"/> and never wraps. At most <see cref="MetricsLimits.MaxKeysPerDay"/> distinct keys are
    /// kept per day; page views of further keys are added to <see cref="MetricsLimits.CollectiveKey"/>, so the total of
    /// the day stays right. A batch adds its keys in ordinal order, so the keys kept at the limit do not depend on
    /// dictionary enumeration order. A store may drop the days older than <see cref="MetricsLimits.MaxDays"/> days.
    /// </summary>
    /// <param name="batch">The deltas; see <see cref="MetricsBatch.Validate"/> for the rules.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the deltas are stored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="batch"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The batch is not valid; <see cref="ArgumentOutOfRangeException"/> is one case.</exception>
    ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken);

    /// <summary>Reads the counters of an inclusive range of UTC days. The result is bounded by <see cref="MetricsLimits.MaxDays"/>.</summary>
    /// <param name="query">The range; see <see cref="MetricsQuery.Validate"/> for the rules.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The days with counters, oldest first; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range is not valid.</exception>
    ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken);
}
