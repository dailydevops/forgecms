namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>The result of <see cref="IMetricsStore.ReadAsync"/>.</summary>
/// <param name="Days">The days of the range that have counters, oldest first. Days without any counter are left out.</param>
/// <param name="HasMore">
/// <see langword="true"/> when the store cut the result short: <paramref name="Days"/> then holds the oldest days of
/// the range and later ones are missing. A store cuts only if it has to bound its answer; the in-memory store never does.
/// </param>
public sealed record MetricsReport(IReadOnlyList<MetricsDay> Days, bool HasMore);
