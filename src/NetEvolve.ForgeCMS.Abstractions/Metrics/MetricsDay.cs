namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>The counters of one UTC day.</summary>
/// <param name="Day">The day.</param>
/// <param name="PageViews">Page views per key; may contain <see cref="MetricsLimits.CollectiveKey"/>. A copy: changing it does not change the store.</param>
/// <param name="Searches">The number of searches.</param>
/// <param name="SearchesWithoutResults">The number of searches without results.</param>
public sealed record MetricsDay(
    DateOnly Day,
    IReadOnlyDictionary<string, long> PageViews,
    long Searches,
    long SearchesWithoutResults
);
