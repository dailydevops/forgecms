namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;

public sealed class PageViewRecorderShutdownTests
{
    private sealed class DisposingStore : IMetricsStore
    {
        public PageViewRecorder? Recorder { get; set; }
        public InMemoryMetricsStore Inner { get; } = new();

        public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The container disposes the recorder while the flush is still running.
            Recorder?.Dispose();
            return Inner.AddAsync(batch, cancellationToken);
        }

        public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken) =>
            Inner.ReadAsync(query, cancellationToken);
    }

    [Test]
    public async Task FlushAsync_RecorderDisposedWhileFlushing_StoresAndDoesNotThrow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new DisposingStore();
        var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(new DateTimeOffset(2031, 5, 6, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<PageViewRecorder>.Instance
        );
        store.Recorder = recorder;
        recorder.Record("/a");

        var stored = await recorder.FlushAsync(ct);

        _ = await Assert.That(stored).IsTrue();
        var report = await store.Inner.ReadAsync(
            new MetricsQuery(new DateOnly(2031, 5, 1), new DateOnly(2031, 5, 31)),
            ct
        );
        _ = await Assert.That(report.Days.SelectMany(d => d.PageViews).Sum(p => p.Value)).IsEqualTo(1L);
    }
}
