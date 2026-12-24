namespace NetEvolve.ForgeCMS.Metrics;

/// <summary>Tells whether the counters are kept in files (<see langword="true"/>) or in memory only.</summary>
/// <param name="IsPersistent">Whether the counters survive a restart.</param>
internal sealed record MetricsStorageState(bool IsPersistent);
