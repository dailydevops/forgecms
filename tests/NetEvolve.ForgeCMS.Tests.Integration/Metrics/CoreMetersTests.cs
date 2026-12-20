namespace NetEvolve.ForgeCMS.Tests.Integration.Metrics;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;
using NetEvolve.ForgeCMS.Tests.Integration.Search;
using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

public class CoreMetersTests
{
    private static readonly string[] AllResults =
    [
        .. ForgeCmsMeters.Tags.CacheResults.Union(ForgeCmsMeters.Tags.StaticResults),
    ];

    private static string Tag(Recorded measurement, string key) => (string)measurement.Tags[key]!;

    [Test]
    public async Task ARunOverEveryKindOfPage_RecordsTheFiguresWithTagsFromTheDeclaredSetsOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new MeterCollector(host.Services.GetRequiredService<IMeterFactory>());

        _ = await host.GetAsync("/about", cancellationToken: ct); // content: cache miss, static miss
        _ = await host.GetAsync("/about", cancellationToken: ct); // memory hit
        await host.ForgetMemoryAsync(ct);
        _ = await host.GetAsync("/about", cancellationToken: ct); // static hit
        _ = await host.GetAsync("/about", h => h["X-Test-User"] = "1", ct); // static bypass: signed in
        _ = await host.GetAsync("/posts/", cancellationToken: ct); // overview
        _ = await host.GetAsync("/posts/post-1", cancellationToken: ct);
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct); // document
        _ = await host.GetAsync("/does-not-exist", cancellationToken: ct); // not found

        var measurements = collector.Measurements;
        _ = await Assert.That(measurements.Select(m => m.Meter).Distinct()).IsEquivalentTo(["NetEvolve.ForgeCMS"]);

        var renders = collector.Of("forgecms.page.render.duration");
        _ = await Assert.That(renders.Count).IsGreaterThan(0);
        _ = await Assert.That(collector.Of("forgecms.markdown.parse.duration").Count).IsGreaterThan(0);
        var cache = collector.Of("forgecms.page.cache.requests").Select(m => Tag(m, "result")).ToArray();
        _ = await Assert.That(cache).Contains("miss");
        _ = await Assert.That(cache).Contains("hit");
        var statics = collector.Of("forgecms.static.requests").Select(m => Tag(m, "result")).ToArray();
        _ = await Assert.That(statics).Contains("miss");
        _ = await Assert.That(statics).Contains("hit");
        _ = await Assert.That(statics).Contains("bypass");

        // Tag membership: every key and every value observed belongs to a declared, bounded set.
        foreach (var m in measurements)
        {
            foreach (var (key, value) in m.Tags)
            {
                var allowed = key switch
                {
                    "outcome" => ForgeCmsMeters.Tags.Outcomes,
                    "target" => ForgeCmsMeters.Tags.Targets,
                    "result" => AllResults,
                    _ => [],
                };
                _ = await Assert.That(allowed).Contains((string)value!);
            }
        }

        var kinds = renders.Select(m => Tag(m, "target")).Distinct().ToArray();
        foreach (var expected in new[] { "content", "overview", "document", "not_found" })
        {
            _ = await Assert.That(kinds).Contains(expected);
        }
    }

    [Test]
    public async Task SearchPages_AreMeasuredAsTheSearchKind_WithoutTheQueryInAnyTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);
        using var collector = new MeterCollector(host.Services.GetRequiredService<IMeterFactory>());

        _ = await host.GetAsync("/search", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        var renders = collector.Of("forgecms.page.render.duration");
        _ = await Assert.That(renders.Select(m => Tag(m, "target")).Distinct()).IsEquivalentTo(["search"]);
        _ = await Assert.That(renders.Count).IsEqualTo(2);
        _ = await Assert
            .That(collector.Measurements.SelectMany(m => m.Tags.Values).Select(v => (string)v!))
            .DoesNotContain("needle");
    }

    [Test]
    public async Task ACacheDurationOfZero_CountsEveryPageRequestAsABypass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            options: o => o.PageCacheDuration = TimeSpan.Zero,
            cancellationToken: ct
        );
        using var collector = new MeterCollector(host.Services.GetRequiredService<IMeterFactory>());

        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        var cache = collector.Of("forgecms.page.cache.requests").Select(m => Tag(m, "result")).ToArray();
        _ = await Assert.That(cache).IsEquivalentTo(["bypass", "bypass"]);
        // The static layer is inactive without a cache duration: also a bypass.
        var statics = collector.Of("forgecms.static.requests").Select(m => Tag(m, "result")).ToArray();
        _ = await Assert.That(statics).IsEquivalentTo(["bypass", "bypass"]);
    }

    [Test]
    public async Task ARenderThatFails_RecordsFailure_AndThrowsTheOriginalExceptionUnchanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new MeterCollector(host.Services.GetRequiredService<IMeterFactory>());
        var renderer = host.Services.GetRequiredService<IPageRenderer>();
        // A slot nothing is registered for: the document branch refuses it.
        var target = new DocumentTarget(
            new DocumentDefinition("/missing.xml", DocumentContentType.Xml, typeof(object), (_, _) => default)
        );

        var thrown = await Assert
            .That(async () => await renderer.RenderAsync(target, ct))
            .Throws<ContentNotFoundException>();

        _ = await Assert.That(thrown!.Message).IsEqualTo("No component is registered for the slot of the document.");
        var duration = collector.Of("forgecms.page.render.duration").Single();
        _ = await Assert.That(Tag(duration, "outcome")).IsEqualTo("failure");
        _ = await Assert.That(Tag(duration, "target")).IsEqualTo("document");
        var errors = collector.Of("forgecms.page.render.errors").Single();
        _ = await Assert.That(Tag(errors, "target")).IsEqualTo("document");
    }

    [Test]
    public async Task AThrowingListener_ChangesNoResponse(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new MeterCollector(host.Services.GetRequiredService<IMeterFactory>(), throwing: true);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);
        var missing = await host.GetAsync("/does-not-exist", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(missing.Status).IsEqualTo(404);
        _ = await Assert.That(collector.Measurements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TheCoreRegistersTheMeterObserverForTheSearchIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);

        var observers = host.Services.GetServices<ISearchIndexObserver>();

        _ = await Assert.That(observers.Select(o => o.GetType())).Contains(typeof(MeterSearchIndexObserver));
    }
}
