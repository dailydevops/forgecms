namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Deltas of one UTC day, added to the stored counters. The only text a batch can carry is a page address key; it
/// holds no search text, referrer, user agent, IP address or identifier.
/// </summary>
/// <param name="Day">The UTC day the deltas belong to. The caller passes it in; a store never reads a clock.</param>
/// <param name="PageViews">Page views per key (an address the route index confirmed). Every value is at least 1.</param>
/// <param name="Searches">The number of searches, at least 0.</param>
/// <param name="SearchesWithoutResults">The number of searches without results, from 0 to <paramref name="Searches"/>.</param>
public sealed record MetricsBatch(
    DateOnly Day,
    IReadOnlyDictionary<string, long> PageViews,
    long Searches,
    long SearchesWithoutResults
)
{
    /// <summary>Checks the batch. A store calls this before it changes anything, so a rejected batch has no effect.</summary>
    /// <exception cref="ArgumentException">A key is not valid (see <see cref="MetricsLimits.IsValidKey"/>), the page views are <see langword="null"/>, or a search count is greater than the number of searches.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A page view delta is zero or negative, or a search count is negative.</exception>
    public void Validate()
    {
        if (PageViews is null)
        {
            throw new ArgumentException("The page views are missing.", nameof(PageViews));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(Searches);
        ArgumentOutOfRangeException.ThrowIfNegative(SearchesWithoutResults);
        if (SearchesWithoutResults > Searches)
        {
            throw new ArgumentException(
                "There cannot be more searches without results than searches.",
                nameof(SearchesWithoutResults)
            );
        }

        foreach (var (key, delta) in PageViews)
        {
            if (!MetricsLimits.IsValidKey(key))
            {
                throw new ArgumentException("A page view key is not valid.", nameof(PageViews));
            }

            ArgumentOutOfRangeException.ThrowIfLessThan(delta, 1L, nameof(PageViews));
        }
    }
}
