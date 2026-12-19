namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SearchCountingTests
{
    private const string Secret = "zebra-needle-query";

    private sealed class RecordingStore : IMetricsStore
    {
        public List<MetricsBatch> Batches { get; } = [];

        public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Batches.Add(batch);
            return ValueTask.CompletedTask;
        }

        public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new MetricsReport([], false));
    }

    private static async Task<(long Searches, long Without)> TotalsAsync(RoutingHost host, RecordingStore store)
    {
        _ = await host.Services.GetRequiredService<PageViewRecorder>().FlushAsync(default);
        return (store.Batches.Sum(b => b.Searches), store.Batches.Sum(b => b.SearchesWithoutResults));
    }

    private static Task<RoutingHost> StartAsync(
        RecordingStore store,
        CancellationToken ct,
        bool fill = true,
        bool build = false,
        Action<ForgeCmsOptions>? options = null
    ) =>
        SearchHost.StartAsync(ct, options: options, fill: fill, build: build, services: s =>
            s.AddSingleton<IMetricsStore>(store)
        );

    [Test]
    public async Task SearchWithResults_CountsOneSearch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((1L, 0L));
    }

    [Test]
    public async Task SearchWithoutResults_CountsOneSearchAndOneWithoutResults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        _ = await host.GetAsync("/search", $"q={Secret}", cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((1L, 1L));
    }

    [Test]
    public async Task SearchWhileBuilding_CountsASearch_NeverWithoutResults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct, fill: false, build: true);

        _ = await host.GetAsync("/search", $"q={Secret}", cancellationToken: ct);

        var (searches, without) = await TotalsAsync(host, store);
        _ = await Assert.That(searches).IsEqualTo(1L);
        _ = await Assert.That(without).IsEqualTo(0L);
    }

    [Test]
    public async Task SecondResultPage_CountsNothing_FirstPageExplicitlyCounts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        _ = await host.GetAsync("/search", "q=needle&page=2", cancellationToken: ct);
        _ = await host.GetAsync("/search", $"q={Secret}&page=2", cancellationToken: ct);
        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((0L, 0L));

        _ = await host.GetAsync("/search", "q=needle&page=1", cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((1L, 0L));
    }

    [Test]
    public async Task Head_CountsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        var head = await host.SendAsync("HEAD", "/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((0L, 0L));
    }

    [Test]
    [Arguments("")]
    [Arguments("q=")]
    [Arguments("q=a&q=b")]
    [Arguments("q=needle&page=abc")]
    [Arguments("q=needle&page=0")]
    [Arguments("q=needle&page=-1")]
    [Arguments("q=needle&page=99999")]
    [Arguments("q=%00%01")]
    public async Task EmptyRejectedAndInvalidPageQueries_CountNothing(string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        _ = await host.GetAsync("/search", query, cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((0L, 0L));
    }

    [Test]
    public async Task QueryText_NeverReachesTheStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct);

        _ = await host.GetAsync("/search", $"q={Secret}", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        _ = await TotalsAsync(host, store);

        _ = await Assert.That(store.Batches.Count).IsGreaterThan(0);
        foreach (var batch in store.Batches)
        {
            _ = await Assert.That(batch.PageViews.Count).IsEqualTo(0);
            foreach (var (key, _) in batch.PageViews)
            {
                _ = await Assert.That(key).DoesNotContain("needle");
            }
        }

        _ = await Assert.That(string.Join('|', store.Batches.Select(b => b.ToString()))).DoesNotContain("needle");
    }

    [Test]
    public async Task SearchPageThatDoesNotExist_CountsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        await using var host = await StartAsync(store, ct, options: o => o.Search.Enabled = false);

        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((0L, 0L));
    }

    [Test]
    public async Task ShadowedSearchAddress_CountsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new RecordingStore();
        var pages = StandardSite
            .Pages()
            .Append(new SeedPage("pages/find.md", "Real content", "real", StandardSite.Meta(("permalink", "/search"))))
            .ToList();
        await using var host = await SearchHost.StartAsync(ct, pages: pages, services: s =>
            s.AddSingleton<IMetricsStore>(store)
        );

        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(await TotalsAsync(host, store)).IsEqualTo((0L, 0L));
    }

    [Test]
    public async Task Counters_SurviveARestart_WithTheFileStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var dir = new TempDir();
        await using (var host = await SearchHost.StartAsync(ct, o => o.Metrics.DataDirectory = dir.Path))
        {
            _ = await host.GetAsync("/search", $"q={Secret}", cancellationToken: ct);
            _ = await host.Services.GetRequiredService<PageViewRecorder>().FlushAsync(ct);
        }

        await using var again = await SearchHost.StartAsync(ct, o => o.Metrics.DataDirectory = dir.Path);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await again
            .Services.GetRequiredService<IMetricsStore>()
            .ReadAsync(new MetricsQuery(today.AddDays(-1), today.AddDays(1)), ct);

        _ = await Assert.That(report.Days.Sum(d => d.Searches)).IsEqualTo(1L);
        _ = await Assert.That(report.Days.Sum(d => d.SearchesWithoutResults)).IsEqualTo(1L);
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fcms-" + Guid.NewGuid().ToString("N"));

        public TempDir() => _ = Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, true);
    }
}
