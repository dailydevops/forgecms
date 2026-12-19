namespace NetEvolve.ForgeCMS.Metrics;

using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Keeps the daily counters in memory, at most <see cref="MetricsLimits.MaxDays"/> days (the oldest are dropped).
/// Counters are lost on restart.
/// </summary>
internal sealed class InMemoryMetricsStore : IMetricsStore, IMetricsCollectiveStore
{
    // ponytail: one lock for all days; counting is a few additions, shard per day if contention ever shows.
    private readonly Lock _gate = new();
    private readonly SortedDictionary<DateOnly, DayCounters> _days = [];

    public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) =>
        AddAsync(batch, 0, cancellationToken);

    public ValueTask AddAsync(MetricsBatch batch, long collectiveViews, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        cancellationToken.ThrowIfCancellationRequested();
        batch.Validate();

        lock (_gate)
        {
            if (!_days.TryGetValue(batch.Day, out var day))
            {
                day = new DayCounters();
                _days[batch.Day] = day;
            }

            day.Apply(batch, collectiveViews);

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
                    days.Add(day.ToDay(date));
                }
            }
        }

        return ValueTask.FromResult(new MetricsReport(days, false));
    }
}
