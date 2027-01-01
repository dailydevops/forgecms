namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Unit.Routing;

public class DocumentLinkWalkTests
{
    private sealed record Walk(
        List<ContentDiagnosticEntry> Entries,
        List<(string Url, int Line)> External,
        List<AssetPath> Used
    );

    private static async Task<Walk> RunAsync(string markdown, bool disableHtml = false, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var index = new StubRouteIndex();
        index.Routes["/about"] = RouteNotFound.Instance;
        index.Routes["/ok"] = new SectionOverviewRoute("posts", new ContentPath("posts"), "Posts", null);
        index.Routes["/dir/file.png"] = new PageAssetRoute(new AssetPath("pages/dir/file.png"), false);
        var walk = new Walk([], [], []);
        await DocumentLinkWalk.RunAsync(
            new LinkResolver(index, null, null),
            new ContentPath("pages/dir/index.md"),
            markdown,
            walk.Entries.Add,
            CancellationToken.None,
            disableHtml,
            _ => ValueTask.FromResult<string?>("/dir/"),
            (url, line) => walk.External.Add((url, line)),
            walk.Used.Add
        );
        return walk;
    }

    private static string[] Targets(Walk walk) =>
        [.. walk.Entries.Select(e => e.Arguments.Values.GetValueOrDefault("target") ?? string.Empty)];

    [Test]
    public async Task MarkdownLinks_AreCheckedAndReportedWithTheirLine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var walk = await RunAsync(
            "[ok](/ok)\n\n[gone](/gone) ![img](/media/none.png)\n\n![here](file.png) [rel](missing) [top](#a) [q](?b)\n\n[out](https://example.org/x)",
            ct: ct
        );

        _ = await Assert.That(Targets(walk)).IsEquivalentTo(["/gone", "/media/none.png", "missing"]);
        var gone = walk.Entries[0];
        _ = await Assert.That(gone.Code).IsEqualTo(ContentDiagnosticCodes.BrokenInternalLink);
        _ = await Assert.That(gone.SourcePath).IsEqualTo("pages/dir/index.md");
        _ = await Assert
            .That(gone.Message)
            .IsEqualTo("Link target '/gone' does not resolve to a page (line 3 of the content).");
        _ = await Assert.That(gone.Arguments.Values["reason"]).IsEqualTo("noPage");
        _ = await Assert.That(gone.Arguments.Values["kind"]).IsEqualTo("link");
        _ = await Assert.That(gone.Arguments.Values["line"]).IsEqualTo("3");
        var image = walk.Entries[1];
        _ = await Assert.That(image.Code).IsEqualTo(ContentDiagnosticCodes.BrokenAssetReference);
        _ = await Assert.That(image.Message).StartsWith("Image target '/media/none.png' does not resolve to an asset");
        _ = await Assert.That(image.Arguments.Values["reason"]).IsEqualTo("noAsset");
        _ = await Assert.That(walk.Used).IsEquivalentTo([new AssetPath("pages/dir/file.png")]);
        _ = await Assert.That(walk.External).IsEquivalentTo([("https://example.org/x", 7)]);
    }

    [Test]
    public async Task InvalidTargets_AreNamedAsInvalidAndCutForDisplay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var walk = await RunAsync($"[x](/a%2Fb/{new string('z', 200)})", ct: ct);

        var entry = await Assert.That(walk.Entries).HasSingleItem();
        _ = await Assert.That(entry!.Arguments.Values["reason"]).IsEqualTo("invalidTarget");
        _ = await Assert.That(entry.Message).Contains("is not a valid internal target");
        _ = await Assert.That(entry.Arguments.Values["target"]!.Length).IsLessThanOrEqualTo(100);
    }

    [Test]
    public async Task RawHtml_IsCheckedWithTheLineOfTheElement(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var walk = await RunAsync(
            "text <a href=\"/inline-gone\">x</a> <a href=\"https://example.org\">e</a>\n\n<div>\n<p>\n<img src=\"/media/block.png\">\n</p>\n</div>",
            ct: ct
        );

        _ = await Assert.That(Targets(walk)).IsEquivalentTo(["/inline-gone", "/media/block.png"]);
        _ = await Assert.That(walk.Entries[0].Message).StartsWith("The 'a' element target '/inline-gone'");
        _ = await Assert.That(walk.Entries[0].Arguments.Values["line"]).IsEqualTo("1");
        _ = await Assert.That(walk.Entries[1].Arguments.Values["line"]).IsEqualTo("5");
        _ = await Assert.That(walk.Entries[1].Arguments.Values["kind"]).IsEqualTo("img");
        _ = await Assert.That(walk.External).IsEmpty();
    }

    [Test]
    public async Task DisabledHtml_IsNotChecked(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var walk = await RunAsync(
            "<a href=\"/gone\">x</a>\n\n<div><a href=\"/gone2\">y</a></div>",
            disableHtml: true,
            ct: ct
        );

        _ = await Assert.That(walk.Entries).IsEmpty();
    }

    [Test]
    public async Task TooManyLinks_StopTheWalkWithOneLimitEntryFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var links = string.Concat(Enumerable.Repeat("[g](/gone) ", ContentLinkChecker.MaxLinksPerPage + 1));

        var walk = await RunAsync(links, ct: ct);

        _ = await Assert.That(walk.Entries[0].Code).IsEqualTo(ContentDiagnosticCodes.LinkCheckLimit);
        _ = await Assert.That(walk.Entries[0].Arguments.Values["reason"]).IsEqualTo("linkLimit");
        _ = await Assert.That(walk.Entries.Count).IsEqualTo(ContentLinkChecker.MaxLinksPerPage + 1);
    }

    [Test]
    public async Task LongBody_IsCutAndSaysSo(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var walk = await RunAsync(
            "[a](/first)\n\n" + new string('x', ContentLinkChecker.MaxBodyLength) + "\n\n[b](/after)",
            ct: ct
        );

        _ = await Assert.That(walk.Entries[0].Arguments.Values["reason"]).IsEqualTo("bodyCut");
        _ = await Assert.That(Targets(walk)).Contains("/first");
        _ = await Assert.That(Targets(walk)).DoesNotContain("/after");
    }

    [Test]
    public async Task Resolver_SkipsReservedPathsButChecksMedia()
    {
        var index = new StubRouteIndex();
        var options = new ForgeCmsOptions();
        options.ReservedPrefixes.Add("/api");
        var reserved = new NetEvolve.ForgeCMS.Routing.ReservedPathPolicy(
            Microsoft.Extensions.Options.Options.Create(options),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<NetEvolve.ForgeCMS.Routing.ReservedPathPolicy>.Instance
        );
        var assets = new Contracts.Assets.InMemoryAssetStore();
        _ = await assets.SaveAsync(new AssetPath("media/a.png"), new MemoryStream([1]), "image/png", null, default);
        var resolver = new LinkResolver(index, assets, reserved);

        var api = await resolver.ResolveTargetAsync("/api/x", default);
        var stored = await resolver.ResolveTargetAsync("/media/a.png", default);
        var again = await resolver.ResolveTargetAsync("/media/a.png", default);
        var missing = await resolver.ResolveTargetAsync("/media/b.png", default);

        _ = await Assert.That(api.Exists).IsTrue();
        _ = await Assert.That(stored.Asset.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(again).IsEqualTo(stored);
        _ = await Assert.That(missing.Exists).IsFalse();
        _ = await Assert.That(index.Asked).IsEquivalentTo(["/media/a.png", "/media/b.png"]);
    }
}
