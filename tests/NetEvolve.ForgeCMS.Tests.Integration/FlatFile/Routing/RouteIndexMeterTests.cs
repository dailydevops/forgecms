namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class RouteIndexMeterTests
{
    private const string Instrument = "forgecms.route.index.build.duration";

    private sealed class SwitchableConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public bool Broken { get; set; }

        public SiteConfiguration Current => Broken ? throw new InvalidOperationException("broken") : current;
    }

    private static FlatFileContentRouteIndex Create(
        FlatFileFixture fixture,
        ISiteConfigurationProvider provider,
        FlatFileMeters meters
    ) =>
        new(
            new PathGuard(fixture.Root),
            provider,
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentRouteIndex>.Instance,
            null,
            null,
            null,
            meters
        );

    [Test]
    public async Task Rebuild_RecordsSecondsWithTheOutcome_OnTheFlatFileMeter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");
        using var metrics = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = metrics.GetRequiredService<IMeterFactory>();
        using var collector = new MeterCollector(factory);
        using var meters = new FlatFileMeters(factory);
        var provider = new SwitchableConfiguration(
            fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current
        );
        var index = Create(fixture, provider, meters);

        _ = index.Rebuild();
        provider.Broken = true;
        _ = index.Rebuild();

        var recorded = collector.Of(Instrument);
        // The build of the constructor, the second build and the failed one.
        _ = await Assert
            .That(recorded.Select(m => (string)m.Tags["outcome"]!))
            .IsEquivalentTo(["success", "success", "failure"]);
        _ = await Assert
            .That(recorded.All(m => m.Meter == "NetEvolve.ForgeCMS.FlatFile" && m.Unit == "s" && m.Value >= 0))
            .IsTrue();
        _ = await Assert.That(recorded.All(m => m.Tags.Count == 1)).IsTrue();
    }

    [Test]
    public async Task ThrowingListener_DoesNotChangeTheRebuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");
        using var metrics = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = metrics.GetRequiredService<IMeterFactory>();
        using var collector = new MeterCollector(factory, throwing: true);
        using var meters = new FlatFileMeters(factory);
        var provider = new SwitchableConfiguration(
            fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current
        );
        var index = Create(fixture, provider, meters);

        var applied = index.Rebuild();
        provider.Broken = true;
        var failed = index.Rebuild();

        _ = await Assert.That(applied).IsTrue();
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(collector.Measurements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Registration_GivesTheIndexTheMeterOfTheHostFactory(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var collector = new MeterCollector(fixture.Services.GetRequiredService<IMeterFactory>());

        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();

        _ = await Assert.That(collector.Of(Instrument).Select(m => (string)m.Tags["outcome"]!)).Contains("success");
    }
}
