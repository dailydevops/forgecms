namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;

/// <summary>Folder pages and overviews end with a slash, single files do not; the other form redirects once (WP-120d).</summary>
public partial class FolderAddressTests
{
    private static readonly SeedPage Guide = new("pages/docs/guide/index.md", "Guide", "![pic](pic.png)");

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? extra = null,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [.. StandardSite.Pages(), Guide, .. extra ?? []],
            services: services,
            cancellationToken: ct
        );

    [GeneratedRegex("<img src=\"([^\"]*)\"")]
    private static partial Regex ImageSource();

    [Test]
    public async Task FolderPage_ServesWithSlash_AndThePlainFormRedirectsKeepingTheQuery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var served = await host.GetAsync("/docs/guide/", cancellationToken: ct);
        var moved = await host.GetAsync("/docs/guide", "?a=b%20c&d=%26", cancellationToken: ct);

        _ = await Assert.That(served.Status).IsEqualTo(200);
        _ = await Assert.That(served.Body).Contains("<h1>Guide</h1>");
        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(moved.Header("Location")).IsEqualTo("/docs/guide/?a=b%20c&d=%26");
        _ = await Assert.That(moved.Body).IsEmpty();
    }

    [Test]
    public async Task SingleFilePage_ServesWithoutSlash_AndTheSlashFormRedirects(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var served = await host.GetAsync("/about", cancellationToken: ct);
        var moved = await host.GetAsync("/about/", "?x=1", cancellationToken: ct);

        _ = await Assert.That(served.Status).IsEqualTo(200);
        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(moved.Header("Location")).IsEqualTo("/about?x=1");
    }

    [Test]
    public async Task Overviews_EndWithSlash_AndThePlainFormRedirects(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var docs = await host.GetAsync("/docs/", cancellationToken: ct);
        var docsPlain = await host.GetAsync("/docs", cancellationToken: ct);
        var posts = await host.GetAsync("/posts/", cancellationToken: ct);
        var postsPlain = await host.GetAsync("/posts", "?q=1", cancellationToken: ct);

        _ = await Assert.That(docs.Status).IsEqualTo(200);
        _ = await Assert.That(docsPlain.Status).IsEqualTo(301);
        _ = await Assert.That(docsPlain.Header("Location")).IsEqualTo("/docs/");
        _ = await Assert.That(posts.Status).IsEqualTo(200);
        _ = await Assert.That(postsPlain.Header("Location")).IsEqualTo("/posts/?q=1");
    }

    [Test]
    [Arguments("/docs/guide", "")]
    [Arguments("/docs/guide//", "")]
    [Arguments("/docs/guide", "?a=1")]
    [Arguments("/docs/guide//", "?a=1&b=%0d%0a")]
    [Arguments("/about/", "")]
    [Arguments("/about//", "?a=1")]
    [Arguments("/docs", "")]
    [Arguments("/posts", "?page=2")]
    [Arguments("/posts/page/2/", "")]
    [Arguments("/posts/page/1", "")]
    public async Task Redirect_NeverChainsAndNeverLoops(string path, string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(query);
        await using var host = await StartAsync(ct: ct);

        var first = await host.GetAsync(path, query, cancellationToken: ct);
        var location = first.Header("Location");
        var target = new Uri(new Uri("http://site.test"), location);
        var second = await host.GetAsync(
            Uri.UnescapeDataString(target.AbsolutePath),
            target.Query,
            cancellationToken: ct
        );

        _ = await Assert.That(first.Status).IsEqualTo(301);
        _ = await Assert.That(location).StartsWith("/").And.DoesNotStartWith("//");
        _ = await Assert.That(second.Status).IsNotEqualTo(301);
        _ = await Assert.That(second.Header("Location")).IsEmpty();
    }

    [Test]
    [Arguments("/start", "/start/")]
    [Arguments("/start/", "")]
    [Arguments("/team", "/start/")]
    [Arguments("/team/", "/start/")]
    [Arguments("/solo/", "/solo")]
    [Arguments("/solo", "")]
    [Arguments("/note", "/solo")]
    [Arguments("/note/", "/solo")]
    public async Task Permalink_WithOneTrailingSlash_RedirectsOnceToTheConfirmedAddress(
        string path,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(expected);
        await using var host = await StartAsync(
            [
                new("pages/team/index.md", "Team", "x", StandardSite.Meta(("permalink", "/start/"))),
                new("pages/note.md", "Note", "x", StandardSite.Meta(("permalink", "/solo/"))),
            ],
            ct: ct
        );

        var first = await host.GetAsync(path, cancellationToken: ct);

        if (expected.Length == 0)
        {
            _ = await Assert.That(first.Status).IsEqualTo(200);
            return;
        }

        _ = await Assert.That(first.Status).IsEqualTo(301);
        _ = await Assert.That(first.Header("Location")).IsEqualTo(expected);
        var second = await host.GetAsync(expected, cancellationToken: ct);
        _ = await Assert.That(second.Status).IsEqualTo(200);
    }

    [Test]
    [Arguments("//evil.example/")]
    [Arguments("//evil.example//")]
    [Arguments("/\\evil.example")]
    [Arguments("/\\evil.example/")]
    [Arguments("/docs%2Fguide")]
    [Arguments("/docs%2Fguide/")]
    [Arguments("/docs%2fguide")]
    [Arguments("/docs/./guide")]
    [Arguments("/docs/../docs/guide")]
    [Arguments("/docs/guide/.")]
    [Arguments("/docs/guide/..")]
    [Arguments("/docs/guide/../")]
    [Arguments("/%2e%2e/docs/guide")]
    [Arguments("/docs//guide")]
    [Arguments("/docs//guide/")]
    [Arguments("/Docs/Guide")]
    public async Task Redirect_NeverTargetsAnotherHostOrAnUnconfirmedPath(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, "?next=//evil.example", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
    }

    [Test]
    public async Task Redirect_QueryWithMarkupAndLineBreaks_IsReEncodedInTheLocation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(
            "/docs/guide",
            "?next=//evil.example&x=%0d%0aSet-Cookie:%20a=b&y=<b>",
            cancellationToken: ct
        );

        var location = response.Header("Location");
        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(location).StartsWith("/docs/guide/?");
        _ = await Assert.That(location).DoesNotContain("\r").And.DoesNotContain("\n").And.DoesNotContain("<");
        _ = await Assert.That(location).Contains("%0D%0A");
    }

    [Test]
    public async Task FolderPageWithAPermalink_ServesAtTheFolderFormOfTheTarget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/team/index.md", "Team", "x", StandardSite.Meta(("permalink", "/crew")))],
            ct: ct
        );

        var served = await host.GetAsync("/crew/", cancellationToken: ct);
        var plain = await host.GetAsync("/crew", cancellationToken: ct);
        var derived = await host.GetAsync("/team", cancellationToken: ct);
        var derivedSlash = await host.GetAsync("/team/", cancellationToken: ct);

        _ = await Assert.That(served.Status).IsEqualTo(200);
        _ = await Assert.That(plain.Header("Location")).IsEqualTo("/crew/");
        _ = await Assert.That(derived.Header("Location")).IsEqualTo("/crew/");
        _ = await Assert.That(derivedSlash.Header("Location")).IsEqualTo("/crew/");
    }

    [Test]
    public async Task PageCache_HasOneEntryForBothForms_AndNeverCachesARedirect(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var redirects = new[]
        {
            await host.GetAsync("/docs/guide", cancellationToken: ct),
            await host.GetAsync("/docs/guide", cancellationToken: ct),
            await host.GetAsync("/docs/guide//", cancellationToken: ct),
            await host.GetAsync("/docs", cancellationToken: ct),
        };
        var rendersAfterRedirects = host.Parts.Counter.Renders;
        _ = await host.GetAsync("/docs/guide/", cancellationToken: ct);
        _ = await host.GetAsync("/docs/guide/", cancellationToken: ct);
        _ = await host.GetAsync("/docs/guide", cancellationToken: ct);
        _ = await host.GetAsync("/docs/", cancellationToken: ct);
        _ = await host.GetAsync("/docs/", cancellationToken: ct);

        _ = await Assert.That(redirects.All(r => r.Status == 301)).IsTrue();
        _ = await Assert.That(rendersAfterRedirects).IsEqualTo(0);
        // One render for the page and one for the overview, however often and in whichever form they are asked for.
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task Links_OfCardsMenusAndPaging_CarryTheCanonicalForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("posts/hello/index.md", "Hello", "x", null, StandardSite.Day.AddDays(50))],
            ct: ct
        );

        var overview = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(overview.Body).Contains("<a href=\"/posts/hello/\">Hello</a>");
        _ = await Assert.That(overview.Body).Contains("<a href=\"/posts/post-5\">Post 5</a>");
        _ = await Assert.That(overview.Body).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(overview.Body).Contains("rel=\"next\" href=\"/posts/page/2\"");
        _ = await Assert.That(second.Body).Contains("rel=\"prev\" href=\"/posts/\"");
        _ = await Assert.That(second.Body).DoesNotContain("href=\"/posts\"");
        _ = await Assert
            .That((await host.GetAsync("/posts/page/2/", cancellationToken: ct)).Header("Location"))
            .IsEqualTo("/posts/page/2");
    }

    [Test]
    public async Task RelativeReference_OfAFolderPage_IsServedAtTheAddressABrowserBuilds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(
            new AssetPath("pages/docs/guide/pic.png"),
            new MemoryStream([1, 2, 3]),
            "image/png",
            null,
            ct
        );
        await using var host = await StartAsync(
            [new SeedPage("pages/docs/guide/pic.png", "pic")],
            s => s.AddSingleton<IAssetStore>(assets),
            ct
        );
        var page = await host.GetAsync("/docs/guide/", cancellationToken: ct);
        var src = ImageSource().Match(page.Body).Groups[1].Value;

        // What a browser asks for when it resolves the reference against the address of the page.
        var address = new Uri(new Uri("http://site.test/docs/guide/"), src);
        var file = await host.GetAsync(address.AbsolutePath, cancellationToken: ct);

        _ = await Assert.That(src).IsEqualTo("pic.png");
        _ = await Assert.That(address.AbsolutePath).IsEqualTo("/docs/guide/pic.png");
        _ = await Assert.That(file.Status).IsEqualTo(200);
        _ = await Assert.That(file.Header("Content-Type")).IsEqualTo("image/png");
        _ = await Assert
            .That((await host.GetAsync("/docs/guide/pic.png/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
    }
}
