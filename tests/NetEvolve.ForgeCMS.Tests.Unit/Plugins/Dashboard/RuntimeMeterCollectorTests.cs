namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using System.Diagnostics.Metrics;
using NetEvolve.ForgeCMS.Plugins.Dashboard;

public class RuntimeMeterCollectorTests
{
    private static KeyValuePair<string, object?> Gen(string value) => new("gc.heap.generation", value);

    private sealed class Fake : IDisposable
    {
        // Meter names of a test double; the collector listens to whatever names it is given, no real timing involved.
        // Unique names: tests run in parallel and a listener sees every meter of its name.
        private readonly string _id = Guid.NewGuid().ToString("N");
        public Meter Runtime { get; }
        public Meter Hosting { get; }
        public Histogram<double> Duration { get; }
        public UpDownCounter<long> Active { get; }
        public long WorkingSet { get; set; } = 100;

        public Fake()
        {
            Runtime = new Meter("test.runtime." + _id);
            Hosting = new Meter("test.hosting." + _id);
            _ = Runtime.CreateObservableUpDownCounter("dotnet.process.memory.working_set", () => WorkingSet);
            _ = Runtime.CreateObservableCounter("dotnet.gc.heap.total_allocated", () => 2000L);
            _ = Runtime.CreateObservableUpDownCounter("dotnet.thread_pool.thread.count", () => 7L);
            _ = Runtime.CreateObservableUpDownCounter("dotnet.thread_pool.queue.length", () => 3L);
            _ = Runtime.CreateObservableCounter("dotnet.gc.collections", () =>
                new[]
                {
                    new Measurement<long>(10, Gen("gen0")),
                    new Measurement<long>(5, Gen("gen1")),
                    new Measurement<long>(2, Gen("gen2")),
                    new Measurement<long>(99, Gen("unexpected")),
                }
            );
            _ = Runtime.CreateCounter<long>("dotnet.unrelated");
            Duration = Hosting.CreateHistogram<double>("http.server.request.duration", "s");
            Active = Hosting.CreateUpDownCounter<long>("http.server.active_requests");
        }

        public void Dispose()
        {
            Runtime.Dispose();
            Hosting.Dispose();
        }
    }

    private static RuntimeMeterCollector Start(Fake fake)
    {
        var collector = new RuntimeMeterCollector(fake.Runtime.Name, fake.Hosting.Name);
        collector.Start();
        return collector;
    }

    [Test]
    public async Task Snapshot_ReadsTheObservableInstruments()
    {
        using var fake = new Fake();
        using var collector = Start(fake);

        var figures = collector.Snapshot();

        _ = await Assert.That(figures.WorkingSetBytes).IsEqualTo(100L);
        _ = await Assert.That(figures.AllocatedBytes).IsEqualTo(2000L);
        _ = await Assert.That(figures.Threads).IsEqualTo(7L);
        _ = await Assert.That(figures.QueueLength).IsEqualTo(3L);
        _ = await Assert.That(figures.Gen0Collections).IsEqualTo(10L);
        _ = await Assert.That(figures.Gen1Collections).IsEqualTo(5L);
        _ = await Assert.That(figures.Gen2Collections).IsEqualTo(2L);
    }

    [Test]
    public async Task Snapshot_TakesTheCurrentValueEachTime()
    {
        using var fake = new Fake();
        using var collector = Start(fake);
        _ = collector.Snapshot();
        fake.WorkingSet = 555;

        _ = await Assert.That(collector.Snapshot().WorkingSetBytes).IsEqualTo(555L);
    }

    [Test]
    public async Task Requests_AreCountedWithTheirMeanDuration_IgnoringTags()
    {
        using var fake = new Fake();
        using var collector = Start(fake);
        fake.Duration.Record(0.5, new KeyValuePair<string, object?>("http.route", "/secret/{id}"));
        fake.Duration.Record(1.5, new KeyValuePair<string, object?>("http.response.status_code", 500));

        var figures = collector.Snapshot();

        _ = await Assert.That(figures.Requests).IsEqualTo(2L);
        _ = await Assert.That(figures.MeanRequestMilliseconds).IsEqualTo(1000d);
    }

    [Test]
    public async Task ActiveRequests_FollowTheDeltas_AndNeverGoNegative()
    {
        using var fake = new Fake();
        using var collector = Start(fake);
        fake.Active.Add(1);
        fake.Active.Add(1);
        fake.Active.Add(-1);
        _ = await Assert.That(collector.Snapshot().ActiveRequests).IsEqualTo(1L);

        fake.Active.Add(-5);
        _ = await Assert.That(collector.Snapshot().ActiveRequests).IsEqualTo(0L);
    }

    [Test]
    public async Task BeforeAnyMeasurement_FiguresAreEmpty_NotZero()
    {
        using var collector = new RuntimeMeterCollector("test.nothing." + Guid.NewGuid(), "test.nothing2");
        collector.Start();

        var figures = collector.Snapshot();

        _ = await Assert.That(figures.WorkingSetBytes).IsNull();
        _ = await Assert.That(figures.Gen0Collections).IsNull();
        _ = await Assert.That(figures.MeanRequestMilliseconds).IsNull();
        _ = await Assert.That(figures.Requests).IsEqualTo(0L);
    }

    [Test]
    public async Task Collector_IgnoresOtherMeters()
    {
        using var fake = new Fake();
        using var other = new Meter("some.other.meter");
        using var collector = Start(fake);
        var counter = other.CreateObservableUpDownCounter("dotnet.process.memory.working_set", () => 12345L);

        _ = await Assert.That(collector.Snapshot().WorkingSetBytes).IsEqualTo(100L);
        GC.KeepAlive(counter);
    }

    [Test]
    public async Task DefaultCollector_ListensToTheBuiltInMeters()
    {
        using var collector = new RuntimeMeterCollector();
        collector.Start();

        var figures = collector.Snapshot();

        _ = await Assert.That(figures.WorkingSetBytes is > 0).IsTrue();
        _ = await Assert.That(figures.Threads is > 0).IsTrue();
    }

    [Test]
    public async Task HostedService_StartsAndStops(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = new RuntimeMeterCollector();

        await collector.StartAsync(ct);
        await collector.StopAsync(ct);

        _ = await Assert.That(collector.Snapshot().WorkingSetBytes is > 0).IsTrue();
    }
}
