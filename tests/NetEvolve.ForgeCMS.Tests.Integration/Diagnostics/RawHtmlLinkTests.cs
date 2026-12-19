namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class RawHtmlLinkTests
{
    private static readonly SeedPage[] Targets = [new("pages/about.md", "About", "about")];

    private static Task<RoutingHost> StartAsync(
        string body,
        bool disableHtml,
        CancellationToken ct,
        Action<IServiceCollection>? services = null
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", body), .. Targets],
            o => o.DisableHtml = disableHtml,
            services,
            cancellationToken: ct
        );

    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> RunAsync(RoutingHost host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        return host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md");
    }

    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> StoredAsync(
        string body,
        CancellationToken ct,
        bool disableHtml = false
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(body, disableHtml, ct);
        return await RunAsync(host, ct);
    }

    [Test]
    [Arguments("<img src=\"/media/gone.png\">", "BrokenAssetReference", "img")]
    [Arguments("<img srcset=\"/media/a.png 1x, /media/b.png 2x\">", "BrokenAssetReference", "img")]
    [Arguments("<a href=\"/nowhere\">x</a>", "BrokenInternalLink", "a")]
    [Arguments("<a href=\"/media/gone.pdf\">x</a>", "BrokenAssetReference", "a")]
    [Arguments("<picture><source srcset=\"/media/gone.webp\"></picture>", "BrokenAssetReference", "source")]
    [Arguments("<video src=\"/media/v.mp4\"></video>", "BrokenAssetReference", "video")]
    [Arguments("<video poster=\"/media/p.png\"></video>", "BrokenAssetReference", "video")]
    [Arguments("<audio src=\"/media/a.mp3\"></audio>", "BrokenAssetReference", "audio")]
    [Arguments("<link rel=\"stylesheet\" href=\"/nowhere.css\">", "BrokenInternalLink", "link")]
    public async Task EveryElementOfTheList_ReportsABrokenTarget_WithTheElementAsKind(
        string html,
        string code,
        string kind,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        var entries = await StoredAsync("Text\n\n" + html + "\n", ct);

        _ = await Assert.That(entries.Count).IsGreaterThanOrEqualTo(1);
        _ = await Assert.That(entries.All(e => e.Code == code)).IsTrue();
        _ = await Assert.That(entries.All(e => e.Arguments.Values["kind"] == kind)).IsTrue();
        _ = await Assert.That(entries[0].Arguments.Values["line"]).IsEqualTo("3");
        _ = await Assert.That(entries[0].Message).Contains("line 3");
    }

    [Test]
    public async Task SrcsetCandidates_AreCheckedOneByOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entries = await StoredAsync("<img srcset=\"/media/a.png 1x, /about 2x, /media/b.png 3x\">", ct);

        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries[0].Message).Contains("/media/a.png");
        _ = await Assert.That(entries[1].Message).Contains("/media/b.png");
    }

    [Test]
    public async Task WorkingTargetsAndSkippedValues_YieldNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "<a href=\"/about\">a</a> <a href=\"https://example.test/x\">b</a> <img src=\"data:image/png;base64,AAAA\">\n\n"
            + "<a href=\"javascript:void(0)\">c</a> <a href=\"#top\">d</a> <a href=\"mailto:a@example.test\">e</a> <img src=\"//cdn.example.test/x.png\">\n\n"
            + "<script src=\"/gone.js\"></script> <iframe src=\"/gone\"></iframe> <form action=\"/gone\"></form> <img onerror=\"/gone\" alt=\"/gone\">";

        _ = await Assert.That(await StoredAsync(body, ct)).IsEmpty();
    }

    [Test]
    public async Task RelativeRootRelativeAndEncodedPaths_ResolveLikeMarkdownLinks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                new SeedPage(
                    "pages/docs/guide/index.md",
                    "G",
                    "<img src=\"pic.png\"> <img src=\"./pic.png\"> <img src=\"gone.png\"> <a href=\"../note\">n</a> <a href=\"../nope\">x</a> <img src=\"/media/a%20b.png\"> <img src=\"/%2e%2e/x.png\">"
                ),
                new SeedPage("pages/docs/guide/pic.png", "pic"),
                new SeedPage("pages/docs/note.md", "N", "x"),
            ],
            cancellationToken: ct
        );
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);

        var entries = host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/docs/guide/index.md");

        _ = await Assert
            .That(entries.Select(e => e.Arguments.Values["target"]).ToArray())
            .IsEquivalentTo(["gone.png", "../nope", "/media/a%20b.png", "/%2e%2e/x.png"]);
    }

    [Test]
    public async Task HtmlInBlocksListsQuotesAndInlines_IsFound_WithTheLineOfTheTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "Inline <img src=\"/a1.png\"> here\n\n"
            + "- item <img src=\"/a2.png\">\n"
            + "- <div>\n  <img src=\"/a3.png\">\n  </div>\n\n"
            + "> quote <a href=\"/a4\">x</a>\n\n"
            + "<div>\n<p>\n<img\n   src=\"/a5.png\">\n</p>\n</div>\n";

        var entries = await StoredAsync(body, ct);

        _ = await Assert
            .That(entries.Select(e => $"{e.Arguments.Values["target"]}@{e.Arguments.Values["line"]}").ToArray())
            .IsEquivalentTo(["/a1.png@1", "/a2.png@3", "/a3.png@5", "/a4@8", "/a5.png@12"]);
    }

    [Test]
    public async Task HtmlInCodeSpansAndFencedCode_IsNotAReference(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "Use `<img src=\"/a.png\">` here.\n\n```html\n<img src=\"/b.png\">\n```\n\n    <img src=\"/c.png\">\n";

        _ = await Assert.That(await StoredAsync(body, ct)).IsEmpty();
    }

    [Test]
    public async Task WithDisableHtml_RawHtmlCountsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = "<img src=\"/a.png\">\n\ntext <a href=\"/b\">x</a>\n\n![md](/c.png)";

        var entries = await StoredAsync(body, ct, disableHtml: true);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message).Contains("/c.png");
    }

    [Test]
    public async Task DraftCheck_SeesTheSameReferences_AndHonorsDisableHtml(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = "x <img src=\"/media/gone.png\">\n\n<a href=\"/nowhere\">y</a>";

        await using var on = await StartAsync(body, false, ct);
        await using var off = await StartAsync(body, true, ct);
        var withHtml = await on
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckAsync(new ContentPath("pages/d.md"), body, null, ct);
        var withoutHtml = await off
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckAsync(new ContentPath("pages/d.md"), body, null, ct);
        var stored = await RunAsync(on, ct);

        _ = await Assert
            .That(withHtml.Select(e => (e.Code, e.Message)))
            .IsEquivalentTo(stored.Select(e => (e.Code, e.Message)));
        _ = await Assert.That(withHtml.Count).IsEqualTo(2);
        _ = await Assert.That(withoutHtml).IsEmpty();
    }

    [Test]
    public async Task ThePipelineIsTheRenderersOne_SoALinkOfAnExtensionIsChecked(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Footnotes belong to the advanced extensions of the renderer; the content of a footnote holds a link.
        var entries = await StoredAsync("Text[^1]\n\n[^1]: [gone](/nowhere)\n", ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Message).Contains("target '/nowhere'");
    }

    [Test]
    public async Task MoreThanTheLimit_ReportsOneLimitEntry_AndNothingBeyondIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            string.Concat(Enumerable.Repeat("<img src=\"/about\">\n\n", ContentLinkChecker.MaxLinksPerPage))
            + "[a](/nowhere1)\n\n<img src=\"/nowhere2.png\"> [b](/nowhere3)\n";

        var entries = await StoredAsync(body, ct);

        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Code).IsEqualTo(ContentDiagnosticCodes.LinkCheckLimit);
        _ = await Assert.That(entries[0].Arguments.Values["reason"]).IsEqualTo("linkLimit");
    }

    [Test]
    public async Task HtmlAndMarkdownShareTheLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            string.Concat(Enumerable.Repeat("[a](/about) ", 4990))
            + "\n\n"
            + string.Concat(Enumerable.Range(0, 30).Select(i => $"<img src=\"/nowhere{i}.png\"> "));

        var entries = await StoredAsync(body, ct);

        _ = await Assert.That(entries.Count(e => e.Code == ContentDiagnosticCodes.LinkCheckLimit)).IsEqualTo(1);
        _ = await Assert.That(entries.Count(e => e.Code == ContentDiagnosticCodes.BrokenAssetReference)).IsEqualTo(10);
    }

    [Test]
    public async Task TheLimitEntry_SurvivesTheCapOfEntriesPerPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Concat(
            Enumerable.Repeat("<img src=\"/nowhere.png\"> ", ContentLinkChecker.MaxLinksPerPage + 1)
        );

        var entries = await StoredAsync(body, ct);

        _ = await Assert.That(entries.Count).IsLessThanOrEqualTo(ContentDiagnosticsCollector.MaxPerSource);
        _ = await Assert.That(entries.Count(e => e.Code == ContentDiagnosticCodes.LinkCheckLimit)).IsEqualTo(1);
    }

    [Test]
    public async Task ExactlyTheLimit_IsNoLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Concat(Enumerable.Repeat("<img src=\"/about\"> ", ContentLinkChecker.MaxLinksPerPage));

        _ = await Assert.That(await StoredAsync(body, ct)).IsEmpty();
    }

    [Test]
    public async Task ACutBody_ReportsOneEntry_AndTheLimitIsNotReportedTwice(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "<img src=\"/nowhere.png\">\n\n"
            + new string('x', ContentLinkChecker.MaxBodyLength)
            + string.Concat(Enumerable.Repeat("\n\n<img src=\"/late.png\">", ContentLinkChecker.MaxLinksPerPage + 5));

        var entries = await StoredAsync(body, ct);

        var limit = entries.Single(e => e.Code == ContentDiagnosticCodes.LinkCheckLimit);

        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(limit.Arguments.Values["reason"]).IsEqualTo("bodyCut");
        _ = await Assert.That(entries.Single(e => e.Code != limit.Code).Message).Contains("/nowhere.png");
    }

    [Test]
    public async Task ALongValue_IsAnInvalidTarget_NotAnException(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entries = await StoredAsync($"<img src=\"/{new string('a', 100_000)}\"> <a href=\"/nowhere\">x</a>", ct);

        _ = await Assert.That(entries.Count).IsEqualTo(2);
        _ = await Assert.That(entries[0].Arguments.Values["reason"]).IsEqualTo("invalidTarget");
        _ = await Assert.That(entries[0].Arguments.Values["target"].Length).IsLessThanOrEqualTo(100);
    }

    [Test]
    [Timeout(120_000)]
    public async Task HostileMarkup_NeverFailsThePass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join(
            "\n\n",
            "<img src=\"unclosed",
            "<a <a <a href='x",
            new string('<', 50_000),
            "<IMG sRc=\"/m1.png\" SRC=\"/m2.png\">",
            "<!-- <img src=\"/c1.png\"> --> <![CDATA[ <img src=\"/c2.png\"> ]]>",
            "<img src=\"a\0b.png\">",
            string.Concat(Enumerable.Repeat("<img src=\"/t.png\">", 100_000))
        );

        await using var host = await StartAsync(body, false, ct);
        var entries = await RunAsync(host, ct);

        _ = await Assert.That(entries.Any(e => e.Code == ContentDiagnosticCodes.LinkCheckLimit)).IsTrue();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("/m2.png", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(entries.Any(e => e.Message.Contains("/c1.png", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task AssetUsage_SeesTheUsersInRawHtml_AndNotWithDisableHtml(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(new AssetPath("media/logo.png"), new MemoryStream([1]), "image/png", null, ct);
        var body = "<img srcset=\"/media/logo.png 1x\">";

        await using var on = await StartAsync(body, false, ct, s => s.AddSingleton<IAssetStore>(assets));
        await using var off = await StartAsync(body, true, ct, s => s.AddSingleton<IAssetStore>(assets));
        var usedOn = await UsersAsync(on, ct);
        var usedOff = await UsersAsync(off, ct);

        _ = await Assert.That(usedOn).IsEquivalentTo(["pages/d.md"]);
        _ = await Assert.That(usedOff).IsEmpty();
    }

    private static async Task<IReadOnlyList<string>> UsersAsync(RoutingHost host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var checker = new ContentLinkChecker(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<IContentDiagnosticsSink>(),
            NullLogger<ContentLinkChecker>.Instance,
            options: host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<NetEvolve.ForgeCMS.ForgeCmsOptions>>()
        )
        {
            Debounce = TimeSpan.FromHours(1),
        };
        await checker.RunAsync(ct);
        var result = await ((IAssetUsage)checker).FindAsync(new AssetPath("media/logo.png"), 10, ct);
        return [.. result.Users.Select(u => u.Value)];
    }
}
