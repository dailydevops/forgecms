namespace NetEvolve.ForgeCMS.Metrics;

using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Implemented by the stores of the core. The contract cannot carry the collective key in a batch, so page views of an
/// address that is no valid key are passed in as a number and added to the collective row. A host store does not
/// implement it; such views are then not stored.
/// </summary>
internal interface IMetricsCollectiveStore
{
    ValueTask AddAsync(MetricsBatch batch, long collectiveViews, CancellationToken cancellationToken);
}
