namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using NetEvolve.ForgeCMS.Abstractions.Templates;
using static SeoTestHost;

public class SeoHeadSnapshotTests
{
    private static readonly DateTimeOffset Day = new(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);

    private static NavigationItem Crumb(string title, string path) => new(title, U(path));

    private static Task<string> Render(HeadModel model, CancellationToken ct) => RenderAsync(model, ct: ct);

    private static async Task Snapshot(HeadModel model, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Verify(
            (await Render(model, ct))
                .Replace("/>", "/>\n", StringComparison.Ordinal)
                .Replace("</script>", "</script>\n", StringComparison.Ordinal),
            "html"
        );
    }

    [Test]
    public Task Article_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.Article, "/posts/first") with
            {
                Title = "First post",
                Image = U("/img/first.png"),
                Published = Day,
                Modified = Day.AddDays(1),
                Authors = ["Jane Doe", "Joe Roe"],
                Breadcrumbs =
                [
                    Crumb("Example Site", "/"),
                    Crumb("Posts", "/posts/"),
                    Crumb("First post", "/posts/first"),
                ],
            },
            ct
        );

    [Test]
    public Task Page_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.Page, "/about") with
            {
                Title = "About us",
                Breadcrumbs = [Crumb("Example Site", "/"), Crumb("About us", "/about")],
            },
            ct
        );

    [Test]
    public Task Home_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(Base(HeadPageKind.Home, "/") with { Title = "Welcome" }, ct);

    [Test]
    public Task Overview_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.Overview, "/posts/") with
            {
                Title = "All posts",
                Breadcrumbs = [Crumb("Example Site", "/"), Crumb("All posts", "/posts/")],
            },
            ct
        );

    [Test]
    public Task TermPage_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.TermPage, "/tags/news/") with
            {
                Title = "news",
                Description = null,
                Breadcrumbs = [Crumb("Example Site", "/"), Crumb("Tags", "/tags/"), Crumb("news", "/tags/news/")],
            },
            ct
        );

    [Test]
    public Task TermOverview_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.TermOverview, "/tags/") with
            {
                Title = "Tags",
                Description = null,
                Breadcrumbs = [Crumb("Example Site", "/"), Crumb("Tags", "/tags/")],
            },
            ct
        );

    [Test]
    public Task Author_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.Author, "/authors/jane/") with
            {
                Title = "Jane Doe",
                Description = null,
                Image = U("/img/jane.png"),
                Breadcrumbs =
                [
                    Crumb("Example Site", "/"),
                    Crumb("Authors", "/authors/"),
                    Crumb("Jane Doe", "/authors/jane/"),
                ],
            },
            ct
        );

    [Test]
    public Task AuthorOverview_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            Base(HeadPageKind.AuthorOverview, "/authors/") with
            {
                Title = "Authors",
                Description = null,
                Breadcrumbs = [Crumb("Example Site", "/"), Crumb("Authors", "/authors/")],
            },
            ct
        );

    [Test]
    public Task Search_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            new HeadModel
            {
                Title = "Search",
                SiteName = "Example Site",
                Language = "en",
                Kind = HeadPageKind.Search,
            },
            ct
        );

    [Test]
    public Task NotFound_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            new HeadModel
            {
                Title = "Example Site",
                SiteName = "Example Site",
                Language = "en",
                Kind = HeadPageKind.NotFound,
            },
            ct
        );

    [Test]
    public Task Draft_MatchesSnapshot(CancellationToken ct) =>
        Snapshot(
            new HeadModel
            {
                Title = "Unpublished post",
                SiteName = "Example Site",
                Language = "en",
                Kind = HeadPageKind.Article,
                IsDraft = true,
                Description = "A preview.",
                Published = Day,
                Authors = ["Jane Doe"],
            },
            ct
        );
}
