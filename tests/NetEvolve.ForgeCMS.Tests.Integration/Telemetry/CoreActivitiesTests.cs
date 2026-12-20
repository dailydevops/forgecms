namespace NetEvolve.ForgeCMS.Tests.Integration.Telemetry;

using System.Diagnostics;
using Markdig;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;
using NetEvolve.ForgeCMS.Tests.Integration.Search;
using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

public class CoreActivitiesTests
{
    private sealed class CancellingConfigurator : IMarkdownPipelineConfigurator
    {
        public void Configure(MarkdownPipelineBuilder builder) =>
            builder.DocumentProcessed += _ => throw new OperationCanceledException();
    }

    private static readonly string[] AllResults =
    [
        .. ForgeCmsMeters.Tags.CacheResults.Union(ForgeCmsMeters.Tags.StaticResults),
    ];

    private static readonly string[] SpanNames =
    [
        "forgecms.page.render",
        "forgecms.markdown.parse",
        "forgecms.page.cache",
        "forgecms.static.request",
        "forgecms.search.index.build",
    ];

    private static string Tag(RecordedActivity activity, string key) => (string)activity.Tags[key]!;

    [Test]
    public async Task ARunOverEveryKindOfPage_ProducesTheSpansWithTagsFromTheDeclaredSetsOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new ActivityCollector(host.Services.GetRequiredService<ActivitySourceFactory>());

        _ = await host.GetAsync("/about", cancellationToken: ct); // content: cache miss, static miss
        _ = await host.GetAsync("/about", cancellationToken: ct); // memory hit
        await host.ForgetMemoryAsync(ct);
        _ = await host.GetAsync("/about", cancellationToken: ct); // static hit
        _ = await host.GetAsync("/about", h => h["X-Test-User"] = "1", ct); // static bypass: signed in
        _ = await host.GetAsync("/posts/", cancellationToken: ct); // overview
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct); // document
        _ = await host.GetAsync("/does-not-exist", cancellationToken: ct); // not found

        var spans = collector.Activities;
        _ = await Assert.That(spans.Select(s => s.Source).Distinct()).IsEquivalentTo(["NetEvolve.ForgeCMS"]);
        _ = await Assert.That(spans.All(s => s.Kind == ActivityKind.Internal)).IsTrue();
        _ = await Assert.That(spans.Select(s => s.Name).Distinct().Except(SpanNames)).IsEmpty();

        var renders = collector.Of("forgecms.page.render");
        _ = await Assert.That(renders.Count).IsGreaterThan(0);
        _ = await Assert.That(collector.Of("forgecms.markdown.parse").Count).IsGreaterThan(0);
        var cache = collector.Of("forgecms.page.cache").Select(s => Tag(s, "result")).ToArray();
        _ = await Assert.That(cache).Contains("miss");
        _ = await Assert.That(cache).Contains("hit");
        var statics = collector.Of("forgecms.static.request").Select(s => Tag(s, "result")).ToArray();
        _ = await Assert.That(statics).Contains("miss");
        _ = await Assert.That(statics).Contains("hit");
        _ = await Assert.That(statics).Contains("bypass");
        // A render happens on a cache miss only: the memory hit has no render span.
        var kinds = renders.Select(s => Tag(s, "target")).Distinct().ToArray();
        foreach (var expected in new[] { "content", "overview", "document", "not_found" })
        {
            _ = await Assert.That(kinds).Contains(expected);
        }

        foreach (var span in spans)
        {
            foreach (var (key, value) in span.Tags)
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

            _ = await Assert.That(span.StatusDescription).IsNull();
            _ = await Assert.That(span.EventCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task TheSpansOfARequest_AreDescendantsOfTheAspNetCoreRequestActivity(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new ActivityCollector(
            host.Services.GetRequiredService<ActivitySourceFactory>(),
            false,
            "Microsoft.AspNetCore"
        );

        _ = await host.GetAsync("/about", cancellationToken: ct);

        var cache = collector.Of("forgecms.page.cache").Single();
        // The ASP.NET Core sources are not scoped to this host: the request is the one the cache span hangs under.
        // The response can be returned before the request span has stopped (a span is recorded only then), so wait for it.
        await collector.WaitForAsync(
            activities => activities.Any(a => a.TraceId == cache.TraceId && a.SpanId == cache.ParentSpanId),
            $"the ASP.NET Core request span {cache.ParentSpanId} of trace {cache.TraceId}",
            cancellationToken: ct
        );
        var all = collector.Activities.ToDictionary(a => a.SpanId);
        var request = all[cache.ParentSpanId!];
        _ = await Assert.That(request.Name).IsEqualTo("Microsoft.AspNetCore.Hosting.HttpRequestIn");
        var render = collector.Of("forgecms.page.render").Single(r => Tag(r, "target") == "content");
        _ = await Assert.That(AncestorsOf(render, all)).Contains(cache.SpanId);
        _ = await Assert.That(AncestorsOf(render, all)).Contains(request.SpanId);
        var markdown = collector.Of("forgecms.markdown.parse");
        _ = await Assert.That(markdown.Count).IsGreaterThan(0);
        foreach (var parse in markdown)
        {
            _ = await Assert.That(AncestorsOf(parse, all)).Contains(request.SpanId);
        }
    }

    private static List<string> AncestorsOf(RecordedActivity span, Dictionary<string, RecordedActivity> all)
    {
        var chain = new List<string>();
        for (
            var parent = span.ParentSpanId;
            parent is not null;
            parent = all.TryGetValue(parent, out var p) ? p.ParentSpanId : null
        )
        {
            chain.Add(parent);
        }

        return chain;
    }

    [Test]
    public async Task SearchPages_AreTracedAsTheSearchTarget_WithoutTheQueryInAnyAttribute(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);
        using var collector = new ActivityCollector(host.Services.GetRequiredService<ActivitySourceFactory>());

        _ = await host.GetAsync("/search", cancellationToken: ct);
        _ = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        var renders = collector.Of("forgecms.page.render");
        _ = await Assert.That(renders.Select(s => Tag(s, "target")).Distinct()).IsEquivalentTo(["search"]);
        _ = await Assert.That(renders.Count).IsEqualTo(2);
        _ = await Assert
            .That(collector.Activities.SelectMany(a => a.Tags.Values).Select(v => (string)v!))
            .DoesNotContain("needle");
    }

    [Test]
    public async Task ARenderThatFails_IsAnErrorSpanWithoutText_AndThrowsTheOriginalExceptionUnchanged(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new ActivityCollector(host.Services.GetRequiredService<ActivitySourceFactory>());
        var renderer = host.Services.GetRequiredService<IPageRenderer>();
        // A slot nothing is registered for: the document branch refuses it.
        var target = new DocumentTarget(
            new DocumentDefinition("/missing.xml", DocumentContentType.Xml, typeof(object), (_, _) => default)
        );

        var thrown = await Assert
            .That(async () => await renderer.RenderAsync(target, ct))
            .Throws<ContentNotFoundException>();

        _ = await Assert.That(thrown!.Message).IsEqualTo("No component is registered for the slot of the document.");
        var span = collector.Of("forgecms.page.render").Single();
        _ = await Assert.That(Tag(span, "outcome")).IsEqualTo("failure");
        _ = await Assert.That(Tag(span, "target")).IsEqualTo("document");
        _ = await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(span.StatusDescription).IsNull();
        _ = await Assert.That(span.EventCount).IsEqualTo(0);
        _ = await Assert.That(span.Tags.ContainsKey("error.type")).IsFalse();
    }

    [Test]
    public async Task ACancelledRender_IsNotAnError_OnAnySpan(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(
            services: s => s.AddSingleton<IMarkdownPipelineConfigurator>(new CancellingConfigurator()),
            cancellationToken: ct
        );
        using var collector = new ActivityCollector(host.Services.GetRequiredService<ActivitySourceFactory>());

        try
        {
            _ = await host.GetAsync("/about", cancellationToken: ct);
        }
        catch (OperationCanceledException)
        {
            // The cancellation reaches the caller; what matters is how the spans ended.
        }

        var spans = collector.Activities;
        _ = await Assert.That(spans.Select(s => s.Name)).Contains("forgecms.page.render");
        _ = await Assert.That(spans.Select(s => s.Name)).Contains("forgecms.markdown.parse");
        _ = await Assert.That(spans.Any(s => s.Status == ActivityStatusCode.Error)).IsFalse();
    }

    [Test]
    public async Task AThrowingListener_ChangesNoResponse(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(cancellationToken: ct);
        using var collector = new ActivityCollector(
            host.Services.GetRequiredService<ActivitySourceFactory>(),
            throwing: true
        );

        var first = await host.GetAsync("/about", cancellationToken: ct);
        await host.ForgetMemoryAsync(ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);
        var missing = await host.GetAsync("/does-not-exist", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(missing.Status).IsEqualTo(404);
        _ = await Assert.That(collector.Activities.Count).IsEqualTo(0);
    }
}
