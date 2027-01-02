namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class ForgeCmsMetersTests : IDisposable
{
    private readonly ListLoggerProvider _logs = new();
    private readonly ServiceProvider _provider;
    private readonly ForgeCmsMeters _meters;

    public ForgeCmsMetersTests()
    {
        _provider = new ServiceCollection()
            .AddMetrics()
            .AddLogging(b => b.AddProvider(_logs))
            .AddSingleton<ForgeCmsMeters>()
            .BuildServiceProvider();
        _meters = _provider.GetRequiredService<ForgeCmsMeters>();
    }

    public void Dispose()
    {
        _meters.Dispose();
        _provider.Dispose();
        _logs.Dispose();
    }

    private MeterCollector Listen(bool throwing = false) =>
        new(_provider.GetRequiredService<IMeterFactory>(), throwing);

    [Test]
    public async Task Meter_HasTheDecidedNameVersionAndOnlyThoseInstruments(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        _meters.SearchBuild(TimeSpan.FromSeconds(1), true);
        _meters.SearchUpdates(2);
        _meters.EndMarkdown(_meters.BeginMarkdown());
        _meters.EndRender(_meters.BeginRender(), new NotFoundTarget("/x"), false);
        _meters.CacheRequest("hit");
        _meters.StaticRequest("hit");

        var seen = collector.Measurements;
        _ = await Assert.That(seen.Select(m => m.Meter).Distinct()).IsEquivalentTo(["NetEvolve.ForgeCMS"]);
        _ = await Assert
            .That(seen.Select(m => m.Instrument).Distinct().Order(StringComparer.Ordinal))
            .IsEquivalentTo([
                "forgecms.markdown.parse.duration",
                "forgecms.page.cache.requests",
                "forgecms.page.render.duration",
                "forgecms.page.render.errors",
                "forgecms.search.index.build.duration",
                "forgecms.search.index.updates",
                "forgecms.static.requests",
            ]);
        _ = await Assert
            .That(seen.Where(m => m.Instrument.EndsWith(".duration", StringComparison.Ordinal)).Select(m => m.Unit!))
            .IsEquivalentTo(["s", "s", "s"]);
    }

    [Test]
    public async Task SearchBuild_RecordsSecondsAndOutcome(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        _meters.SearchBuild(TimeSpan.FromMilliseconds(1500), true);
        _meters.SearchBuild(TimeSpan.FromMilliseconds(250), false);

        var recorded = collector.Of("forgecms.search.index.build.duration");
        _ = await Assert.That(recorded.Select(m => m.Value)).IsEquivalentTo([1.5, 0.25]);
        _ = await Assert.That(recorded.Select(m => (string)m.Tags["outcome"]!)).IsEquivalentTo(["success", "failure"]);
    }

    [Test]
    public async Task SearchUpdates_CountsTheItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var observer = new MeterSearchIndexObserver(_meters);
        observer.ItemsApplied(3);
        observer.BuildFinished(10, TimeSpan.FromSeconds(2), true);

        _ = await Assert.That(collector.Of("forgecms.search.index.updates").Single().Value).IsEqualTo(3);
        _ = await Assert.That(collector.Of("forgecms.search.index.build.duration").Single().Value).IsEqualTo(2);
    }

    [Test]
    public async Task Markdown_RecordsADurationWithoutTags(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        _meters.EndMarkdown(_meters.BeginMarkdown());

        var one = collector.Of("forgecms.markdown.parse.duration").Single();
        _ = await Assert.That(one.Tags.Count).IsEqualTo(0);
        _ = await Assert.That(one.Value >= 0).IsTrue();
    }

    [Test]
    public async Task Render_RecordsDurationAndOutcome_AndCountsAnErrorPerTargetKind(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        _meters.EndRender(_meters.BeginRender(), new NotFoundTarget("/synthetic"), true);
        _meters.EndRender(_meters.BeginRender(), new NotFoundTarget("/synthetic"), false);

        var durations = collector.Of("forgecms.page.render.duration");
        _ = await Assert.That(durations.Select(m => (string)m.Tags["outcome"]!)).IsEquivalentTo(["success", "failure"]);
        _ = await Assert
            .That(durations.Select(m => (string)m.Tags["target"]!).Distinct())
            .IsEquivalentTo(["not_found"]);
        var errors = collector.Of("forgecms.page.render.errors").Single();
        _ = await Assert.That(errors.Value).IsEqualTo(1);
        _ = await Assert.That((string)errors.Tags["target"]!).IsEqualTo("not_found");
    }

    [Test]
    public async Task CacheRequests_CountEachResult(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        foreach (var result in ForgeCmsMeters.Tags.CacheResults)
        {
            _meters.CacheRequest(result);
        }

        _ = await Assert
            .That(collector.Of("forgecms.page.cache.requests").Select(m => (string)m.Tags["result"]!))
            .IsEquivalentTo(["hit", "miss", "bypass", "error"]);
    }

    [Test]
    public async Task StaticRequests_CountEachResult(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        foreach (var result in ForgeCmsMeters.Tags.StaticResults)
        {
            _meters.StaticRequest(result);
        }

        _ = await Assert
            .That(collector.Of("forgecms.static.requests").Select(m => (string)m.Tags["result"]!))
            .IsEquivalentTo(["hit", "miss", "bypass"]);
    }

    [Test]
    public async Task ObserverOfAnotherFactory_IsNotHeard(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var other = new ServiceCollection().AddMetrics().BuildServiceProvider();
        using var collector = new MeterCollector(other.GetRequiredService<IMeterFactory>());
        _meters.CacheRequest("hit");

        _ = await Assert.That(collector.Measurements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ThrowingListener_NeverThrowsIntoTheMeasuredPath_AndIsLoggedOncePerKind(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen(throwing: true);

        for (var i = 0; i < 3; i++)
        {
            _meters.SearchBuild(TimeSpan.FromSeconds(1), true);
            _meters.SearchUpdates(1);
            _meters.EndMarkdown(_meters.BeginMarkdown());
            _meters.EndRender(_meters.BeginRender(), new NotFoundTarget("/x"), false);
            _meters.CacheRequest("hit");
            _meters.StaticRequest("miss");
        }

        var warnings = _logs.Entries.Where(e => e.Level == LogLevel.Warning).ToArray();
        // Render records two instruments but is one kind; six kinds, once each, however often it fails.
        _ = await Assert.That(warnings.Length).IsEqualTo(6);
        _ = await Assert.That(collector.Measurements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WithoutAListener_NothingIsTimedOrAllocated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = new NotFoundTarget("/x");
        void RecordEverything()
        {
            var render = _meters.BeginRender();
            _meters.EndRender(render, target, true);
            _meters.EndMarkdown(_meters.BeginMarkdown());
            _meters.CacheRequest("hit");
            _meters.StaticRequest("hit");
            _meters.SearchBuild(TimeSpan.Zero, true);
            _meters.SearchUpdates(1);
        }

        // Warm up every measured call, so that one-time costs are not counted.
        RecordEverything();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            RecordEverything();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        _ = await Assert.That(_meters.BeginRender()).IsEqualTo(0);
        _ = await Assert.That(_meters.BeginMarkdown()).IsEqualTo(0);
        _ = await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task TargetKind_MapsIntoTheDeclaredSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var kinds = new RenderTarget[] { new NotFoundTarget("/x"), new SearchTarget(null, null, string.Empty) };

        foreach (var kind in kinds)
        {
            _ = await Assert.That(ForgeCmsMeters.Tags.Targets).Contains(ForgeCmsMeters.Tags.TargetOf(kind));
        }
    }
}
