namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

internal sealed class RecordingMetricsStore : IMetricsStore
{
    public List<MetricsQuery> Queries { get; } = [];

    public MetricsReport Report { get; set; } = new([], false);

    public bool Fail { get; set; }

    public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Queries.Add(query);
        return Fail ? throw new InvalidOperationException("secret-store-detail") : ValueTask.FromResult(Report);
    }
}
