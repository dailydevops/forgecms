namespace NetEvolve.ForgeCMS.Metrics;

using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>The counters of one UTC day and the rules of the contract for adding to them. Shared by the stores of the core.</summary>
internal sealed class DayCounters
{
    internal Dictionary<string, long> PageViews { get; private init; } = new(StringComparer.Ordinal);

    /// <summary>Gets the number of keys other than the collective key.</summary>
    internal int RealKeys { get; private set; }

    internal long Searches { get; private set; }

    internal long SearchesWithoutResults { get; private set; }

    /// <summary>Adds the deltas of a validated batch, plus <paramref name="collective"/> page views to the collective row.</summary>
    internal void Apply(MetricsBatch batch, long collective = 0)
    {
        foreach (var (key, delta) in batch.PageViews.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var known = PageViews.ContainsKey(key);
            var target = known || RealKeys < MetricsLimits.MaxKeysPerDay ? key : MetricsLimits.CollectiveKey;
            if (!known && target == key)
            {
                RealKeys++;
            }

            PageViews[target] = Add(PageViews.GetValueOrDefault(target), delta);
        }

        if (collective > 0)
        {
            PageViews[MetricsLimits.CollectiveKey] = Add(
                PageViews.GetValueOrDefault(MetricsLimits.CollectiveKey),
                collective
            );
        }

        Searches = Add(Searches, batch.Searches);
        SearchesWithoutResults = Add(SearchesWithoutResults, batch.SearchesWithoutResults);
    }

    /// <summary>Sets the counters read from a file whose values the caller has validated.</summary>
    internal static DayCounters From(Dictionary<string, long> pageViews, long searches, long withoutResults) =>
        new()
        {
            PageViews = pageViews,
            RealKeys = pageViews.Keys.Count(k => k != MetricsLimits.CollectiveKey),
            Searches = searches,
            SearchesWithoutResults = withoutResults,
        };

    internal DayCounters Clone() =>
        new()
        {
            PageViews = new Dictionary<string, long>(PageViews, StringComparer.Ordinal),
            RealKeys = RealKeys,
            Searches = Searches,
            SearchesWithoutResults = SearchesWithoutResults,
        };

    internal MetricsDay ToDay(DateOnly date) =>
        new(date, new Dictionary<string, long>(PageViews, StringComparer.Ordinal), Searches, SearchesWithoutResults);

    private static long Add(long current, long delta) =>
        long.MaxValue - current < delta ? long.MaxValue : current + delta;
}
