namespace NetEvolve.ForgeCMS.Metrics;

using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Keeps the daily counters in memory, at most <see cref="MetricsLimits.MaxDays"/> days (the oldest are dropped).
/// Counters are lost on restart.
/// </summary>
internal sealed class InMemoryMetricsStore : IMetricsStore
{
    private sealed class Day
    {
        public readonly Dictionary<string, long> PageViews = new(StringComparer.Ordinal);
        public int RealKeys;
        public long Searches;
        public long SearchesWithoutResults;
    }

    // ponytail: one lock for all days; counting is a few additions, shard per day if contention ever shows.
    private readonly Lock _gate = new();
    private readonly SortedDictionary<DateOnly, Day> _days = [];

    public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        cancellationToken.ThrowIfCancellationRequested();
        batch.Validate();

        lock (_gate)
        {
            if (!_days.TryGetValue(batch.Day, out var day))
            {
                day = new Day();
                _days[batch.Day] = day;
            }

            foreach (var (key, delta) in batch.PageViews.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var known = day.PageViews.ContainsKey(key);
                var target = known || day.RealKeys < MetricsLimits.MaxKeysPerDay ? key : MetricsLimits.CollectiveKey;
                if (!known && target == key)
                {
                    day.RealKeys++;
                }

                day.PageViews[target] = Add(day.PageViews.GetValueOrDefault(target), delta);
            }

            day.Searches = Add(day.Searches, batch.Searches);
            day.SearchesWithoutResults = Add(day.SearchesWithoutResults, batch.SearchesWithoutResults);

            while (_days.Count > MetricsLimits.MaxDays)
            {
                _ = _days.Remove(_days.Keys.First());
            }
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        query.Validate();

        List<MetricsDay> days = [];
        lock (_gate)
        {
            foreach (var (date, day) in _days)
            {
                if (date >= query.From && date <= query.To)
                {
                    days.Add(
                        new MetricsDay(
                            date,
                            new Dictionary<string, long>(day.PageViews, StringComparer.Ordinal),
                            day.Searches,
                            day.SearchesWithoutResults
                        )
                    );
                }
            }
        }

        return ValueTask.FromResult(new MetricsReport(days, false));
    }

    private static long Add(long current, long delta) =>
        long.MaxValue - current < delta ? long.MaxValue : current + delta;
}
