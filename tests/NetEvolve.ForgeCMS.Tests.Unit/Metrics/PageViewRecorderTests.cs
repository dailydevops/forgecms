namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class PageViewRecorderTests
{
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 23, 59, 0, TimeSpan.Zero);

    private sealed class FailingStore : IMetricsStore
    {
        public bool Fail { get; set; } = true;
        public InMemoryMetricsStore Inner { get; } = new();

        public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) =>
            Fail ? throw new IOException("disk full") : Inner.AddAsync(batch, cancellationToken);

        public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken) =>
            Inner.ReadAsync(query, cancellationToken);
    }

    private sealed class ThrowingClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("clock");
    }

    private static async Task<IReadOnlyDictionary<string, long>> TotalAsync(InMemoryMetricsStore store)
    {
        var report = await store.ReadAsync(
            new MetricsQuery(new DateOnly(2031, 5, 1), new DateOnly(2031, 5, 31)),
            default
        );
        var total = new Dictionary<string, long>();
        foreach (var (key, count) in report.Days.SelectMany(d => d.PageViews))
        {
            total[key] = total.GetValueOrDefault(key) + count;
        }

        return total;
    }

    [Test]
    public async Task Record_OnlyChangesMemory_UntilTheFlush(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.Record("/a");
        recorder.Record("/a");
        recorder.Record(null);
        var before = await TotalAsync(store);
        var flushed = await recorder.FlushAsync(default);

        _ = await Assert.That(before.Count).IsEqualTo(0);
        _ = await Assert.That(flushed).IsTrue();
        _ = await Assert.That((await TotalAsync(store))["/a"]).IsEqualTo(2L);
    }

    [Test]
    public async Task Record_UsesTheUtcDayOfTheClock(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new FakeTimeProvider(Now);
        var store = new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(store, clock, NullLogger<PageViewRecorder>.Instance);

        recorder.Record("/a");
        clock.Advance(TimeSpan.FromMinutes(2));
        recorder.Record("/a");
        _ = await recorder.FlushAsync(default);

        var report = await store.ReadAsync(
            new MetricsQuery(new DateOnly(2031, 5, 6), new DateOnly(2031, 5, 7)),
            default
        );
        _ = await Assert
            .That(report.Days.Select(d => d.Day).ToArray())
            .IsEquivalentTo([new DateOnly(2031, 5, 6), new DateOnly(2031, 5, 7)]);
    }

    [Test]
    [Arguments("(other)")]
    [Arguments("/with\ncontrol")]
    public async Task Record_AddressThatIsNoValidKey_GoesToTheCollectiveRow(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(address);
        var store = new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.Record("/" + new string('x', 300));
        recorder.Record(address);
        recorder.Record("/ok");
        _ = await recorder.FlushAsync(default);

        var total = await TotalAsync(store);
        _ = await Assert.That(total["/ok"]).IsEqualTo(1L);
        _ = await Assert.That(total[MetricsLimits.CollectiveKey]).IsEqualTo(2L);
    }

    [Test]
    public async Task Record_NeverThrows_EvenWhenTheClockFails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var recorder = new PageViewRecorder(
            new InMemoryMetricsStore(),
            new ThrowingClock(),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.Record("/a");

        _ = await Assert.That(await recorder.FlushAsync(default)).IsTrue();
    }

    [Test]
    public async Task FailedFlush_KeepsTheCountersAndLogsWithoutAddresses_ThenRetries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new FailingStore();
        using var logs = new ListLoggerProvider();
        using var factory = new LoggerFactory([logs]);
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            factory.CreateLogger<PageViewRecorder>()
        );
        recorder.Record("/secret-address");
        recorder.Record("/secret-address");

        var failed = await recorder.FlushAsync(default);
        recorder.Record("/secret-address");
        store.Fail = false;
        var retried = await recorder.FlushAsync(default);

        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(retried).IsTrue();
        _ = await Assert.That((await TotalAsync(store.Inner))["/secret-address"]).IsEqualTo(3L);
        _ = await Assert.That(logs.Entries.Any(e => e.Level == LogLevel.Warning)).IsTrue();
        _ = await Assert.That(logs.Entries.Any(e => e.Message.Contains("secret", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Flush_WithNothingPending_DoesNotCallTheStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new FailingStore();
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        _ = await Assert.That(await recorder.FlushAsync(default)).IsTrue();
    }

    [Test]
    public async Task Record_BeyondTheLimitOfAddressesPerDay_CountsTheRestInTheCollectiveRow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        for (var i = 0; i < MetricsLimits.MaxKeysPerDay + 3; i++)
        {
            recorder.Record($"/p{i}");
        }

        recorder.Record("/p0");
        _ = await recorder.FlushAsync(default);

        var total = await TotalAsync(store);
        _ = await Assert.That(total.Count).IsEqualTo(MetricsLimits.MaxKeysPerDay + 1);
        _ = await Assert.That(total[MetricsLimits.CollectiveKey]).IsEqualTo(3L);
        _ = await Assert.That(total["/p0"]).IsEqualTo(2L);
    }

    [Test]
    public async Task Flush_WithAHostStore_StoresTheValidViews(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = new FailingStore { Fail = false };
        using var recorder = new PageViewRecorder(
            host,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.Record("/a");
        recorder.Record(new string('x', 300));
        _ = await recorder.FlushAsync(default);

        _ = await Assert.That((await TotalAsync(host.Inner)).Keys.ToArray()).IsEquivalentTo(["/a"]);
    }

    [Test]
    public async Task Flush_AfterTheRecorderWasDisposed_StillStoresTheViews(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryMetricsStore();
        var recorder = new PageViewRecorder(store, new FakeTimeProvider(Now), NullLogger<PageViewRecorder>.Instance);
        recorder.Record("/a");

        recorder.Dispose();

        _ = await Assert.That(await recorder.FlushAsync(ct)).IsTrue();
        _ = await Assert.That((await TotalAsync(store))["/a"]).IsEqualTo(1L);
    }

    private static async Task<MetricsDay> DayAsync(InMemoryMetricsStore store) =>
        (
            await store.ReadAsync(new MetricsQuery(new DateOnly(2031, 5, 6), new DateOnly(2031, 5, 6)), default)
        ).Days.Single();

    [Test]
    public async Task RecordSearch_CountsSearchesAndThoseWithoutResults(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(
            store,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.RecordSearch(false);
        recorder.RecordSearch(true);
        recorder.RecordSearch(true);
        _ = await recorder.FlushAsync(ct);

        var day = await DayAsync(store);
        _ = await Assert.That(day.Searches).IsEqualTo(3L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(2L);
        _ = await Assert.That(day.PageViews.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Flush_WithOnlySearchCounters_WritesToAHostStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = new FailingStore { Fail = false };
        using var recorder = new PageViewRecorder(
            host,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.RecordSearch(true);
        _ = await recorder.FlushAsync(ct);

        var day = await DayAsync(host.Inner);
        _ = await Assert.That(day.Searches).IsEqualTo(1L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(1L);
    }

    [Test]
    public async Task RecordSearch_FailedFlush_KeepsTheCountersForTheNextOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = new FailingStore();
        using var recorder = new PageViewRecorder(
            host,
            new FakeTimeProvider(Now),
            NullLogger<PageViewRecorder>.Instance
        );
        recorder.RecordSearch(true);
        recorder.RecordSearch(false);

        var failed = await recorder.FlushAsync(ct);
        host.Fail = false;
        _ = await recorder.FlushAsync(ct);

        var day = await DayAsync(host.Inner);
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(day.Searches).IsEqualTo(2L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(1L);
    }

    [Test]
    public async Task RecordSearch_NeverThrows_WhenTheClockFails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var recorder = new PageViewRecorder(
            new InMemoryMetricsStore(),
            new ThrowingClock(),
            NullLogger<PageViewRecorder>.Instance
        );

        recorder.RecordSearch(true);

        _ = await Assert.That(await recorder.FlushAsync(ct)).IsTrue();
    }
}
