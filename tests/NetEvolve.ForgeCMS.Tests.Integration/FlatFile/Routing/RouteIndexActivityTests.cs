namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class RouteIndexActivityTests
{
    private const string Span = "forgecms.route.index.build";

    private sealed class SwitchableConfiguration(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public bool Broken { get; set; }

        public SiteConfiguration Current => Broken ? throw new InvalidOperationException("broken") : current;
    }

    private static FlatFileContentRouteIndex Create(
        FlatFileFixture fixture,
        ISiteConfigurationProvider provider,
        FlatFileActivities activities
    ) =>
        new(
            new PathGuard(fixture.Root),
            provider,
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentRouteIndex>.Instance,
            null,
            null,
            null,
            null,
            activities
        );

    private static ServiceProvider Tracing() =>
        new ServiceCollection().AddLogging().AddTracing().AddSingleton<FlatFileActivities>().BuildServiceProvider();

    [Test]
    public async Task Rebuild_IsARootSpanWithTheOutcome_OnTheFlatFileSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");
        using var tracing = Tracing();
        using var collector = new ActivityCollector(tracing.GetRequiredService<ActivitySourceFactory>());
        var provider = new SwitchableConfiguration(
            fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current
        );
        var index = Create(fixture, provider, tracing.GetRequiredService<FlatFileActivities>());

        _ = index.Rebuild();
        provider.Broken = true;
        _ = index.Rebuild();

        var spans = collector.Of(Span);
        // The build of the constructor, the second build and the failed one.
        _ = await Assert
            .That(spans.Select(s => (string)s.Tags["outcome"]!))
            .IsEquivalentTo(["success", "success", "failure"]);
        _ = await Assert.That(spans.All(s => s.Source == "NetEvolve.ForgeCMS.FlatFile")).IsTrue();
        _ = await Assert.That(spans.All(s => s.Kind == ActivityKind.Internal && s.Tags.Count == 1)).IsTrue();
        _ = await Assert.That(spans.All(s => s.ParentSpanId is null)).IsTrue();
        var failed = spans.Single(s => (string)s.Tags["outcome"]! == "failure");
        _ = await Assert.That(failed.Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(failed.StatusDescription).IsNull();
        _ = await Assert.That(failed.EventCount).IsEqualTo(0);
    }

    [Test]
    public async Task ThrowingListener_DoesNotChangeTheRebuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "");
        using var tracing = Tracing();
        using var collector = new ActivityCollector(
            tracing.GetRequiredService<ActivitySourceFactory>(),
            throwing: true
        );
        var provider = new SwitchableConfiguration(
            fixture.Services.GetRequiredService<ISiteConfigurationProvider>().Current
        );
        var index = Create(fixture, provider, tracing.GetRequiredService<FlatFileActivities>());

        var applied = index.Rebuild();
        provider.Broken = true;
        var failed = index.Rebuild();

        _ = await Assert.That(applied).IsTrue();
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(collector.Activities.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Registration_GivesTheIndexTheSourceOfTheHostFactory(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var collector = new ActivityCollector(fixture.Services.GetRequiredService<ActivitySourceFactory>());

        _ = fixture.Services.GetRequiredService<FlatFileContentRouteIndex>().Rebuild();

        _ = await Assert.That(collector.Of(Span).Select(s => (string)s.Tags["outcome"]!)).Contains("success");
    }
}
