namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class GermanThemeTests
{
    private const string Hostile = "<script>alert(1)</script> \"q\" & <img src=x onerror=alert(2)>";
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static PostCardModel Card(string title = "First post") =>
        new(Path("/posts/first"), title, Date, "Summary.");

    private static Task<string> German(Type slot, ForgeModel model) => ThemeRender.SlotInAsync("de", slot, model);

    private static SearchResultsModel Results(
        SearchQueryError? error = null,
        SearchIndexState state = SearchIndexState.Ready,
        int total = 2,
        string query = "match",
        string title = "First post"
    ) =>
        new(
            query,
            error,
            state,
            total == 0 ? [] : [new SearchResultItem(Path("/p"), title, [new SearchSnippetPart("x", true)], null)],
            total,
            2,
            3,
            Path("/search?page=1"),
            Path("/search?page=3")
        );

    [Test]
    public async Task ThemeToggle_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(ThemeToggle), new ThemeToggleModel(ColorModes.Both)), "html");

    [Test]
    public async Task LanguageSwitcher_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(LanguageSwitcher),
                new LanguageSwitcherModel([
                    new LanguageLink("en", "English", Path("/about"), false),
                    new LanguageLink("de", "Deutsch", Path("/de/about"), true),
                ])
            ),
            "html"
        );

    [Test]
    public async Task Navigation_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(Navigation), ThemeRender.Nav(("Posts", "/posts"))), "html");

    [Test]
    public async Task Sidebar_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(Sidebar), new SidebarModel(ThemeRender.Nav(("Docs", "/docs")))), "html");

    [Test]
    public async Task AuthorBox_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(AuthorBox),
                new AuthorBoxModel([new AuthorProfile("Jane Doe", Path("/authors/jane/"))])
            ),
            "html"
        );

    [Test]
    public async Task AuthorPage_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(AuthorPage),
                new AuthorPageModel(
                    new AuthorProfile("Jane Doe", Path("/authors/jane/")),
                    new PostListModel("Jane Doe", [Card()], 2, 3, Path("/authors/jane/"), Path("/authors/jane/page/3/"))
                )
            ),
            "html"
        );

    [Test]
    public async Task PostList_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(PostList),
                new PostListModel("Posts", [Card()], 2, 3, Path("/posts"), Path("/posts/page/3"))
            ),
            "html"
        );

    [Test]
    public async Task PostNavigation_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(PostNavigation),
                new PostNavigationModel(
                    new NavigationItem("Older post", Path("/posts/old")),
                    new NavigationItem("Newer post", Path("/posts/new"))
                )
            ),
            "html"
        );

    [Test]
    public async Task ReadingTime_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(ReadingTime), new ReadingTimeModel(5, 1000)), "html");

    [Test]
    public async Task RelatedPosts_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(RelatedPosts), new RelatedPostsModel([Card("Post A")])), "html");

    [Test]
    public async Task SeriesNavigation_MatchesSnapshot() =>
        _ = await Verify(
            await German(
                typeof(SeriesNavigation),
                new SeriesNavigationModel("Rust", [new SeriesEntry("Part one", Path("/posts/one"), true)])
            ),
            "html"
        );

    [Test]
    public async Task PageToc_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(PageToc), new PageTocModel([new TocEntry("intro", "Intro", 2)])), "html");

    [Test]
    [Arguments("note")]
    [Arguments("tip")]
    [Arguments("warning")]
    [Arguments("danger")]
    public async Task NoteDirective_MatchesSnapshot(string kind) =>
        _ = await Verify(await German(typeof(NoteDirective), new NoteModel(kind, ThemeRender.Text("Careful"))), "html")
            .UseParameters(kind);

    [Test]
    public async Task NotFound_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(NotFound), new NotFoundModel("/missing")), "html");

    [Test]
    public async Task SearchForm_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(SearchForm), new SearchFormModel("/search", "forge")), "html");

    [Test]
    public async Task SearchResults_WithResults_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(SearchResults), Results(state: SearchIndexState.Building)), "html");

    [Test]
    public async Task SearchResults_Singular_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(SearchResults), Results(total: 1)), "html");

    [Test]
    public async Task SearchResults_NoResults_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(SearchResults), Results(total: 0)), "html");

    [Test]
    public async Task SearchResults_UntitledHit_MatchesSnapshot() =>
        _ = await Verify(await German(typeof(SearchResults), Results(title: " ")), "html");

    [Test]
    [Arguments(SearchQueryError.Empty)]
    [Arguments(SearchQueryError.TooLong)]
    [Arguments(SearchQueryError.TooManyTerms)]
    [Arguments(SearchQueryError.TermTooLong)]
    [Arguments(SearchQueryError.InvalidCharacters)]
    [Arguments(SearchQueryError.InvalidPaging)]
    public async Task SearchResults_Error_MatchesSnapshot(SearchQueryError error) =>
        _ = await Verify(await German(typeof(SearchResults), Results(error)), "html").UseParameters(error);

    [Test]
    public async Task SiteLayout_PreviewAndSkipLink_AreGerman(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var html = await ThemeRender.SlotAsync(
            typeof(SiteLayout),
            ThemeRender.Layout() with
            {
                Language = "de-AT",
                IsPreview = true,
            }
        );

        _ = await Assert
            .That(html)
            .Contains("Zum Inhalt springen")
            .And.Contains("Vorschau – dieser Inhalt ist nicht veröffentlicht");
    }

    [Test]
    public async Task Cascade_ReachesNestedSlotsAndContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RenderFragment content = b =>
        {
            b.OpenComponent<ForgeTemplate>(0);
            b.AddAttribute(1, nameof(ForgeTemplate.Slot), typeof(NoteDirective));
            b.AddAttribute(2, nameof(ForgeTemplate.Model), new NoteModel("tip", ThemeRender.Text("Inhalt")));
            b.CloseComponent();
        };

        var html = await ThemeRender.SlotAsync(
            typeof(SiteLayout),
            ThemeRender.Layout(content: content) with
            {
                Language = "de",
            }
        );

        // Content (note directive) and nested slots (header navigation, sidebar) all read the language of the layout.
        _ = await Assert.That(html).Contains("Tipp").And.Contains("Seitenleiste").And.Contains("Navigation");
        _ = await Assert.That(html).DoesNotContain(">Tip<").And.DoesNotContain("Sidebar");
    }

    [Test]
    public async Task GermanLayoutWithAllSlots_ContainsNoneOfTheEnglishTexts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RenderFragment content = b =>
        {
            b.OpenComponent<ForgeTemplate>(0);
            b.AddAttribute(1, nameof(ForgeTemplate.Slot), typeof(PostLayout));
            b.AddAttribute(
                2,
                nameof(ForgeTemplate.Model),
                new PostModel("Titel", Date, ThemeRender.Text("Text"))
                {
                    Authors = [new AuthorProfile("Jane Doe", Path("/authors/jane/"))],
                    Aids = new ReadingAidsModel
                    {
                        Toc = new PageTocModel([new TocEntry("a", "A", 2)]),
                        ReadingTime = new ReadingTimeModel(5, 1000),
                        RelatedPosts = new RelatedPostsModel([Card("Post A")]),
                        Series = new SeriesNavigationModel("Serie", [new SeriesEntry("Teil eins", Path("/one"), true)]),
                        Navigation = new PostNavigationModel(
                            new NavigationItem("Alt", Path("/old")),
                            new NavigationItem("Neu", Path("/new"))
                        ),
                    },
                }
            );
            b.CloseComponent();
        };
        var layout = ThemeRender.Layout(content: content) with
        {
            Language = "de",
            IsPreview = true,
            LanguageSwitcher = new LanguageSwitcherModel([
                new LanguageLink("en", "English", Path("/about"), false),
                new LanguageLink("de", "Deutsch", Path("/de/about"), true),
            ]),
            Search = new SearchFormModel("/search", string.Empty),
        };

        var html = System.Net.WebUtility.HtmlDecode(await ThemeRender.SlotAsync(typeof(SiteLayout), layout));

        string[] english =
        [
            "Skip to content",
            "Preview –",
            "aria-label=\"Authors\"",
            "aria-label=\"Language\"",
            "aria-label=\"Site search\"",
            "aria-label=\"Sidebar\"",
            "aria-label=\"Series\"",
            "aria-label=\"Related posts\"",
            "aria-label=\"Table of contents\"",
            "Previous and next posts",
            ">Previous<",
            ">Next<",
            "min read",
            "Related posts",
            ">Theme<",
            ">Search<",
        ];
        foreach (var text in english)
        {
            _ = await Assert.That(html).DoesNotContain(text);
        }

        _ = await Assert
            .That(html)
            .Contains("Zum Inhalt springen")
            .And.Contains("Min. Lesezeit")
            .And.Contains("Ähnliche Beiträge");
    }

    [Test]
    public async Task HostileInput_IsEncodedInGerman()
    {
        var notFound = await German(typeof(NotFound), new NotFoundModel(Hostile));
        var search = await German(typeof(SearchResults), Results(query: Hostile));
        var noResults = await German(typeof(SearchResults), Results(total: 0, query: Hostile));

        foreach (var html in new[] { notFound, search, noResults })
        {
            _ = await Assert.That(html).DoesNotContain("<script>").And.DoesNotContain("<img");
        }
    }
}
