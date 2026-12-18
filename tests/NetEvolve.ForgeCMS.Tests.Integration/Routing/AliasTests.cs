namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Tests.Integration.Preview;

public class AliasTests
{
    private static List<object?> L(params string[] values) => [.. values];

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        Action<ForgeCmsOptions>? options = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages, options, cancellationToken: ct);

    private static SeedPage About(params string[] aliases) =>
        new("pages/about.md", "About", "text", StandardSite.Meta(("aliases", L(aliases))));

    [Test]
    public async Task Alias_Answers301_ToTheCurrentAddress_WithoutAHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/old")], ct: ct);

        var response = await host.GetAsync("/old", cancellationToken: ct);
        var served = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/about");
        _ = await Assert.That(served.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Alias_KeepsTheQuery_ReEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/old")], ct: ct);

        var response = await host.GetAsync("/old", "?a=1&b=x%20y&c=%3Cs%3E", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/about?a=1&b=x%20y&c=%3Cs%3E");
    }

    [Test]
    public async Task Alias_WithAndWithoutTrailingSlash_AreTheSameAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/old/")], ct: ct);

        var plain = await host.GetAsync("/old", cancellationToken: ct);
        var slash = await host.GetAsync("/old/", cancellationToken: ct);

        foreach (var response in new[] { plain, slash })
        {
            _ = await Assert.That(response.Status).IsEqualTo(301);
            _ = await Assert.That(response.Header("Location")).IsEqualTo("/about");
        }
    }

    [Test]
    public async Task Alias_OfAFolderPage_RedirectsToTheCanonicalFormWithSlash(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/docs/guide/index.md", "Guide", "x", StandardSite.Meta(("aliases", L("/guide"))))],
            ct: ct
        );

        var response = await host.GetAsync("/guide", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/docs/guide/");
    }

    [Test]
    public async Task Alias_OfAMovedPage_GoesStraightToThePermalink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/about.md",
                    "About",
                    "x",
                    StandardSite.Meta(("permalink", "/team"), ("aliases", L("/old")))
                ),
            ],
            ct: ct
        );

        var response = await host.GetAsync("/old", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/team");
    }

    [Test]
    public async Task Alias_CollidingWithARealPage_PageWins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [About("/team"), new SeedPage("pages/team.md", "Team", "the team")],
            ct: ct
        );

        var response = await host.GetAsync("/team", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<h1>Team</h1>");
    }

    [Test]
    public async Task Alias_ClaimedByTwoPages_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                About("/shared"),
                new SeedPage("pages/other.md", "Other", "x", StandardSite.Meta(("aliases", L("/shared")))),
            ],
            ct: ct
        );

        var response = await host.GetAsync("/shared", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
    }

    [Test]
    public async Task Alias_OfADraft_LooksLikeAnUnknownAddress_ToThePublic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(
            ct,
            extraPages:
            [
                new SeedPage(
                    "pages/soon.md",
                    "Soon",
                    "x",
                    StandardSite.Meta(("draft", true), ("aliases", L("/old-soon")))
                ),
            ]
        );
        await using var _h = host;

        var alias = await host.GetAsync("/old-soon", cancellationToken: ct);
        var unknown = await host.GetAsync("/never-heard-of", cancellationToken: ct);

        _ = await Assert.That(alias.Status).IsEqualTo(404);
        _ = await Assert.That(alias.Status).IsEqualTo(unknown.Status);
        _ = await Assert.That(alias.Header("Location")).IsEmpty();
        _ = await Assert
            .That(alias.Body.Replace("/old-soon", "/x", StringComparison.Ordinal))
            .IsEqualTo(unknown.Body.Replace("/never-heard-of", "/x", StringComparison.Ordinal));
        _ = await Assert.That(alias.Body).DoesNotContain("Soon");
    }

    [Test]
    public async Task Alias_OfADraft_RedirectsOnlyWhereTheDraftIsVisible(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, _, _) = await PreviewHost.StartAsync(
            ct,
            extraPages:
            [
                new SeedPage(
                    "pages/soon.md",
                    "Soon",
                    "x",
                    StandardSite.Meta(("draft", true), ("aliases", L("/old-soon")))
                ),
            ]
        );
        await using var _h = host;

        var editor = await host.GetAsync("/old-soon", headers: PreviewHost.Editor, cancellationToken: ct);
        var draft = await host.GetAsync("/soon", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(draft.Status).IsEqualTo(200);
        _ = await Assert.That(editor.Status).IsEqualTo(301);
        _ = await Assert.That(editor.Header("Location")).IsEqualTo("/soon");
    }

    [Test]
    [Arguments("/media/old")]
    [Arguments("/_forgecms/old")]
    [Arguments("/a b")]
    [Arguments("/a/../b")]
    [Arguments("/https://evil.example/x")]
    [Arguments("//evil.example/x")]
    [Arguments("/a%2Fb")]
    public async Task Alias_OfAnInvalidForm_IsNeverServed_PageStaysReachable(string alias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About(alias, "/ok")], ct: ct);

        var rejected = await host.GetAsync(alias, cancellationToken: ct);
        var ok = await host.GetAsync("/ok", cancellationToken: ct);
        var page = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(rejected.Status).IsNotEqualTo(301);
        _ = await Assert.That(rejected.Header("Location")).IsEmpty();
        _ = await Assert.That(ok.Status).IsEqualTo(301);
        _ = await Assert.That(page.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Alias_BelowAHostReservedPrefix_IsNeverServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/api/old", "/ok")], o => o.ReservedPrefixes.Add("/api"), ct);

        var rejected = await host.GetAsync("/api/old", cancellationToken: ct);
        var ok = await host.GetAsync("/ok", cancellationToken: ct);

        _ = await Assert.That(rejected.Status).IsEqualTo(404);
        _ = await Assert.That(rejected.Header("Location")).IsEmpty();
        _ = await Assert.That(ok.Status).IsEqualTo(301);
    }

    [Test]
    public async Task Alias_ValueOfTheWrongType_DoesNotBreakThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/about.md", "About", "x", StandardSite.Meta(("aliases", 42)))],
            ct: ct
        );

        _ = await Assert.That((await host.GetAsync("/about", cancellationToken: ct)).Status).IsEqualTo(200);
    }

    [Test]
    public async Task Alias_BeyondThePerPageLimit_IsIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About([.. Enumerable.Range(1, 33).Select(n => $"/old-{n}")])], ct: ct);

        _ = await Assert.That((await host.GetAsync("/old-32", cancellationToken: ct)).Status).IsEqualTo(301);
        _ = await Assert.That((await host.GetAsync("/old-33", cancellationToken: ct)).Status).IsEqualTo(404);
    }

    [Test]
    public async Task Alias_Redirect_IsNeverStoredInThePageCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/old")], ct: ct);

        var first = await host.GetAsync("/old", cancellationToken: ct);
        var second = await host.GetAsync("/old", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(301);
        _ = await Assert.That(second.Status).IsEqualTo(301);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(0);
        _ = await Assert.That(first.Header("Cache-Control")).DoesNotContain("max-age");
    }

    [Test]
    public async Task Alias_OnlyGetAndHead_AreRedirected_OtherMethodsAreNotRoutes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([About("/old")], ct: ct);

        var head = await host.SendAsync("HEAD", "/old", cancellationToken: ct);
        var post = await host.SendAsync("POST", "/old", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(301);
        _ = await Assert.That(post.Status).IsNotEqualTo(301);
    }
}
