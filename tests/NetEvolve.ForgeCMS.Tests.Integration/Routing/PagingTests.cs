namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

public class PagingTests
{
    private static Task<RoutingHost> StartAsync(
        PagingStyle style,
        IReadOnlyList<SeedPage>? pages = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(style), pages ?? StandardSite.Pages(), cancellationToken: ct);

    [Test]
    public async Task Path_SecondPage_ListsItsEntriesWithPreviousAndNext(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);

        var response = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Page 2 of 3");
        _ = await Assert.That(response.Body).Contains(">Post 3</a>").And.Contains(">Post 2</a>");
        _ = await Assert.That(response.Body).DoesNotContain(">Post 5</a>");
        _ = await Assert.That(response.Body).Contains("rel=\"prev\" href=\"/posts/\"");
        _ = await Assert.That(response.Body).Contains("rel=\"next\" href=\"/posts/page/3\"");
    }

    [Test]
    public async Task Path_FirstAndLastPage_OmitThePreviousAndNextAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);

        var first = await host.GetAsync("/posts/", cancellationToken: ct);
        var last = await host.GetAsync("/posts/page/3", cancellationToken: ct);

        _ = await Assert.That(first.Body).DoesNotContain("rel=\"prev\"");
        _ = await Assert.That(first.Body).Contains("rel=\"next\" href=\"/posts/page/2\"");
        _ = await Assert.That(last.Body).DoesNotContain("rel=\"next\"");
        _ = await Assert.That(last.Body).Contains("rel=\"prev\" href=\"/posts/page/2\"");
    }

    [Test]
    [Arguments("", "/posts/")]
    [Arguments("?a=1&b=x%20y", "/posts/?a=1&b=x%20y")]
    public async Task Path_ExplicitFirstPage_RedirectsToTheOverview(string query, string location, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);

        var response = await host.GetAsync("/posts/page/1", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(location);
    }

    [Test]
    [Arguments("/posts/page/4")]
    [Arguments("/posts/page/0")]
    [Arguments("/posts/page/01")]
    [Arguments("/posts/page/+2")]
    [Arguments("/posts/page/-1")]
    [Arguments("/posts/page/2.0")]
    [Arguments("/posts/page/abc")]
    [Arguments("/posts/page/")]
    [Arguments("/posts/page/99999999999")]
    [Arguments("/posts/page/2147483647")]
    [Arguments("/posts/seite/2")]
    [Arguments("/posts/page/2/extra")]
    [Arguments("/nothing/page/2")]
    [Arguments("/about/page/2")]
    public async Task Path_PageThatCannotExist_Answers404(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    [Arguments("/posts/page/0")]
    [Arguments("/posts/page/01")]
    [Arguments("/posts/page/-1")]
    [Arguments("/posts/page/abc")]
    [Arguments("/posts/page/99999999999")]
    [Arguments("/posts/page/2147483647")]
    public async Task Path_InvalidPageNumber_AnswersWithoutAStoreQuery(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);
        var before = host.Parts.CountingStore.Queries;

        _ = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(host.Parts.CountingStore.Queries).IsEqualTo(before);
    }

    [Test]
    public async Task Path_RealContentAtAPagingLookingAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            PagingStyle.Path,
            [.. StandardSite.Pages(), new SeedPage("pages/posts/page/2.md", "Real page two", "I am content")],
            ct
        );

        var response = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("I am content");
        _ = await Assert.That(response.Body).DoesNotContain("Page 2 of");
    }

    [Test]
    public async Task Path_QueryParameter_IsIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Path, ct: ct);

        var response = await host.GetAsync("/posts/", "?page=2", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Page 1 of 3");
    }

    [Test]
    public async Task Query_SecondPage_ListsItsEntriesWithPreviousAndNext(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Query, ct: ct);

        var response = await host.GetAsync("/posts/", "?page=2", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Page 2 of 3");
        _ = await Assert.That(response.Body).Contains("rel=\"prev\" href=\"/posts/\"");
        _ = await Assert.That(response.Body).Contains("rel=\"next\" href=\"/posts/?page=3\"");
    }

    [Test]
    [Arguments("?page=1", "/posts/")]
    [Arguments("?page=1&x=y%20z", "/posts/?x=y%20z")]
    [Arguments("?x=1&PAGE=1&y=2", "/posts/?x=1&y=2")]
    public async Task Query_ExplicitFirstPage_RedirectsDroppingOnlyThePagingParameter(
        string query,
        string location,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        await using var host = await StartAsync(PagingStyle.Query, ct: ct);

        var response = await host.GetAsync("/posts/", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(location);
    }

    [Test]
    [Arguments("?page=0")]
    [Arguments("?page=01")]
    [Arguments("?page=abc")]
    [Arguments("?page=-1")]
    [Arguments("?page=")]
    [Arguments("?page")]
    [Arguments("?page=2&page=3")]
    [Arguments("?page=99999999999")]
    [Arguments("?page=2147483647")]
    public async Task Query_InvalidPage_Answers404WithoutAStoreQuery(string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        await using var host = await StartAsync(PagingStyle.Query, ct: ct);
        var before = host.Parts.CountingStore.Queries;

        var response = await host.GetAsync("/posts/", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(host.Parts.CountingStore.Queries).IsEqualTo(before);
    }

    [Test]
    public async Task Query_PageBeyondTheLast_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Query, ct: ct);

        var response = await host.GetAsync("/posts/", "?page=4", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Query_PathStyleAddress_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(PagingStyle.Query, ct: ct);

        var response = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Overview_WithoutPosts_IsOnePageLong(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            PagingStyle.Path,
            [
                new SeedPage("posts/_index.md", "Empty", "intro"),
                new SeedPage("posts/only.md", "Only", "x", null, StandardSite.Day),
            ],
            ct
        );

        var response = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("Page 1 of 1");
        _ = await Assert.That(second.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Paging_UsesTheConfiguredSegmentWord(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        CollectionDefinition[] collections =
        [
            new(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                null,
                "PostLayout",
                ListingPlaces.None,
                2,
                PagingStyle.Path,
                "seite"
            ),
        ];
        await using var host = await RoutingHost.StartAsync(
            collections,
            [.. StandardSite.Pages().Where(p => p.Path.StartsWith("posts/", StringComparison.Ordinal))],
            cancellationToken: ct
        );

        var ok = await host.GetAsync("/posts/seite/2", cancellationToken: ct);
        var other = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(ok.Status).IsEqualTo(200);
        _ = await Assert.That(ok.Body).Contains("href=\"/posts/seite/3\"");
        _ = await Assert.That(other.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Paging_OfAnOverviewAtTheRoot_UsesTheSegmentWithoutADoubleSlash(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        CollectionDefinition[] collections =
        [
            new("all", "all", new UrlPattern("/{path}"), null, "PageLayout", ListingPlaces.None, 1),
        ];
        await using var host = await RoutingHost.StartAsync(
            collections,
            [
                new SeedPage("all/a.md", "A", "x", null, StandardSite.Day),
                new SeedPage("all/b.md", "B", "x", null, StandardSite.Day),
            ],
            cancellationToken: ct
        );

        var first = await host.GetAsync("/", cancellationToken: ct);
        var second = await host.GetAsync("/page/2", cancellationToken: ct);
        var redirect = await host.GetAsync("/page/1", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("rel=\"next\" href=\"/page/2\"");
        _ = await Assert.That(second.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).Contains("rel=\"prev\" href=\"/\"");
        _ = await Assert.That(redirect.Header("Location")).IsEqualTo("/");
    }
}
