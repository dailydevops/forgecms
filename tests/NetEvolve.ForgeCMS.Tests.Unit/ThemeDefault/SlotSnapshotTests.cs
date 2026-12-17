namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class SlotSnapshotTests
{
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 23, 30, 0, TimeSpan.FromHours(-5));

    private static PostCardModel Card(string title = "First post") =>
        new(new Uri("/posts/first", UriKind.Relative), title, Date, "A short summary.");

    [Test]
    public async Task SiteLayout_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout()), "html");

    [Test]
    public async Task PageLayout_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(PageLayout), new PageModel("About", ThemeRender.Text("Body"))),
            "html"
        );

    [Test]
    public async Task PostLayout_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(PostLayout),
                new PostModel("First post", Date, ThemeRender.Text("Body"))
            ),
            "html"
        );

    [Test]
    public async Task PostLayout_WithoutDate_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(PostLayout), new PostModel("Undated", null, ThemeRender.Text("Body"))),
            "html"
        );

    [Test]
    public async Task PostList_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(PostList),
                new PostListModel(
                    "Posts",
                    [Card(), Card("Second post")],
                    2,
                    3,
                    new Uri("/posts", UriKind.Relative),
                    new Uri("/posts/page/3", UriKind.Relative),
                    ThemeRender.Text("Intro text")
                )
            ),
            "html"
        );

    [Test]
    public async Task PostList_SinglePage_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(PostList), new PostListModel("Posts", [Card()], 1, 1)),
            "html"
        );

    [Test]
    public async Task PostCard_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(PostCard), Card()), "html");

    [Test]
    public async Task Navigation_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(Navigation), ThemeRender.Nav(("Posts", "/posts"), ("About", "/about"))),
            "html"
        );

    [Test]
    public async Task Navigation_Empty_RendersNothing() =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(Navigation), ThemeRender.Nav()))
            .IsEqualTo(string.Empty);

    [Test]
    public async Task Header_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(Header),
                new HeaderModel("Sample Site", ThemeRender.Nav(("Posts", "/posts")))
            ),
            "html"
        );

    [Test]
    public async Task Footer_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(Footer),
                new FooterModel("Sample Site", ThemeRender.Nav(("Legal", "/legal")))
            ),
            "html"
        );

    [Test]
    public async Task Sidebar_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(Sidebar), new SidebarModel(ThemeRender.Nav(("Docs", "/docs")))),
            "html"
        );

    [Test]
    public async Task Sidebar_Empty_RendersNothing() =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(Sidebar), new SidebarModel(ThemeRender.Nav())))
            .IsEqualTo(string.Empty);

    [Test]
    public async Task NotFound_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(NotFound), new NotFoundModel("/missing")), "html");

    [Test]
    public async Task ThemeToggle_Both_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(ThemeToggle), new ThemeToggleModel(ColorModes.Both)),
            "html"
        );

    [Test]
    public async Task NoteDirective_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(NoteDirective), new NoteModel("warning", ThemeRender.Text("Careful"))),
            "html"
        );
}
