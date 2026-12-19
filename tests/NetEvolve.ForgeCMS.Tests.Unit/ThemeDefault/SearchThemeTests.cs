namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public class SearchThemeTests
{
    private const string Xss = "\"><script>alert(1)</script>";
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static SearchResultItem Item(string title = "First post", Uri? url = null, DateTimeOffset? date = null) =>
        new(
            url ?? new Uri("/posts/first", UriKind.Relative),
            title,
            [
                new SearchSnippetPart("A ", false),
                new SearchSnippetPart("match", true),
                new SearchSnippetPart(" here", false),
            ],
            date
        );

    private static SearchResultsModel Results(
        string query = "match",
        SearchQueryError? error = null,
        SearchIndexState state = SearchIndexState.Ready,
        IReadOnlyList<SearchResultItem>? items = null,
        int total = 2,
        int page = 1,
        int pages = 1,
        string? previous = null,
        string? next = null
    ) =>
        new(
            query,
            error,
            state,
            items ?? [Item(date: Date), Item("Second post", new Uri("/posts/second", UriKind.Relative))],
            total,
            page,
            pages,
            previous is null ? null : new Uri(previous, UriKind.Relative),
            next is null ? null : new Uri(next, UriKind.Relative)
        );

    private static Task<string> Render(SearchResultsModel model) => ThemeRender.SlotAsync(typeof(SearchResults), model);

    [Test]
    public async Task SearchForm_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel("/search", string.Empty)),
            "html"
        );

    [Test]
    public async Task SearchForm_WithQuery_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel("/search", "forge cms", "term")),
            "html"
        );

    [Test]
    public async Task SearchForm_HasLandmarkLabelAndLimit()
    {
        var html = await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel("/search", string.Empty));

        _ = await Assert
            .That(html)
            .Contains("method=\"get\"")
            .And.Contains("role=\"search\"")
            .And.Contains($"maxlength=\"{SearchLimits.MaxQueryLength}\"")
            .And.Contains("type=\"search\"")
            .And.Contains("<label");
    }

    [Test]
    public async Task SearchForm_HostileValues_AreEncoded()
    {
        var html = await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel("/s" + Xss, Xss, Xss));

        _ = await Assert.That(html).DoesNotContain("<script>").And.DoesNotContain("\"><script");
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("//evil.example/x")]
    public async Task SearchForm_UnsafeAction_RendersNothing(string action)
    {
        var html = await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel(action, "x"));

        _ = await Assert.That(html).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task SiteLayout_WithSearch_RendersFormDirectlyAfterHeader()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(SiteLayout),
            ThemeRender.Layout() with
            {
                Search = new SearchFormModel("/search", "q"),
            }
        );

        _ = await Assert.That(html.IndexOf("</header><form", StringComparison.Ordinal)).IsGreaterThan(0);
    }

    [Test]
    public async Task SiteLayout_WithoutSearch_HasNoForm()
    {
        var html = await ThemeRender.SlotAsync(typeof(SiteLayout), ThemeRender.Layout());

        _ = await Assert.That(html).DoesNotContain("<form").And.DoesNotContain("forge-search");
    }

    [Test]
    public async Task Results_Plural_MatchesSnapshot() => _ = await Verify(await Render(Results()), "html");

    [Test]
    public async Task Results_Singular_MatchesSnapshot() =>
        _ = await Verify(await Render(Results(items: [Item()], total: 1)), "html");

    [Test]
    public async Task Results_FirstPage_MatchesSnapshot() =>
        _ = await Verify(await Render(Results(total: 5, pages: 3, next: "/search?q=match&page=2")), "html");

    [Test]
    public async Task Results_MiddlePage_MatchesSnapshot() =>
        _ = await Verify(
            await Render(
                Results(total: 5, page: 2, pages: 3, previous: "/search?q=match", next: "/search?q=match&page=3")
            ),
            "html"
        );

    [Test]
    public async Task Results_LastPage_MatchesSnapshot() =>
        _ = await Verify(
            await Render(Results(total: 5, page: 3, pages: 3, previous: "/search?q=match&page=2")),
            "html"
        );

    [Test]
    public async Task Results_NoResults_MatchesSnapshot() =>
        _ = await Verify(await Render(Results(items: [], total: 0, pages: 0)), "html");

    [Test]
    public async Task Results_Building_WithResults_MatchesSnapshot() =>
        _ = await Verify(await Render(Results(state: SearchIndexState.Building)), "html");

    [Test]
    public async Task Results_Building_WithoutResults_MatchesSnapshot() =>
        _ = await Verify(
            await Render(Results(state: SearchIndexState.Building, items: [], total: 0, pages: 0)),
            "html"
        );

    [Test]
    public async Task Results_UntitledAndUndated_MatchesSnapshot() =>
        _ = await Verify(await Render(Results(items: [Item(string.Empty)], total: 1)), "html");

    [Test]
    public async Task Results_EmptyQuery_MatchesSnapshot() =>
        _ = await Verify(
            await Render(Results(string.Empty, SearchQueryError.Empty, items: [], total: 0, pages: 0)),
            "html"
        );

    [Test]
    [Arguments(SearchQueryError.TooLong)]
    [Arguments(SearchQueryError.TooManyTerms)]
    [Arguments(SearchQueryError.TermTooLong)]
    [Arguments(SearchQueryError.InvalidCharacters)]
    [Arguments(SearchQueryError.InvalidPaging)]
    public async Task Results_EveryRejection_HasItsOwnAlertNamingTheLimit(SearchQueryError error)
    {
        var html = await Render(Results(string.Empty, error, items: [], total: 0, pages: 0));

        var limit = error switch
        {
            SearchQueryError.TooLong => SearchLimits.MaxQueryLength.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            SearchQueryError.TooManyTerms => SearchLimits.MaxTerms.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            SearchQueryError.TermTooLong => SearchLimits.MaxTermLength.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            SearchQueryError.InvalidPaging => SearchLimits.MaxPage.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            ),
            _ => null,
        };
        _ = await Assert.That(html).Contains("role=\"alert\"").And.DoesNotContain("<ol");
        if (limit is not null)
        {
            _ = await Assert.That(html).Contains(limit);
        }
    }

    [Test]
    public async Task Results_RejectionTexts_AreDistinct()
    {
        var texts = new HashSet<string>();
        foreach (var error in Enum.GetValues<SearchQueryError>())
        {
            _ = texts.Add(await Render(Results(string.Empty, error, items: [], total: 0, pages: 0)));
        }

        _ = await Assert.That(texts.Count).IsEqualTo(Enum.GetValues<SearchQueryError>().Length);
    }

    [Test]
    public async Task Results_EmptyQuery_IsNotAnAlert()
    {
        var html = await Render(Results(string.Empty, SearchQueryError.Empty, items: [], total: 0, pages: 0));

        _ = await Assert.That(html).DoesNotContain("role=\"alert\"");
    }

    [Test]
    public async Task Results_HostileValues_AreEncoded()
    {
        var item = new SearchResultItem(
            new Uri("/ok", UriKind.Relative),
            Xss,
            [new SearchSnippetPart(Xss, true), new SearchSnippetPart(Xss, false)],
            Date
        );
        var html = await Render(Results(Xss, items: [item], total: 1));

        _ = await Assert
            .That(html)
            .DoesNotContain("<script>")
            .And.DoesNotContain("\"><script")
            .And.Contains("&lt;script&gt;");
        _ = await Assert.That(html).Contains("<mark>&quot;&gt;&lt;script&gt;");
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("data:text/html,x")]
    [Arguments("//evil.example/x")]
    public async Task Results_UnsafeAddress_RendersTitleWithoutLink(string address)
    {
        var item = Item("Plain title", new Uri(address, UriKind.RelativeOrAbsolute));
        var html = await Render(Results(items: [item], total: 1));

        _ = await Assert
            .That(html)
            .Contains("Plain title")
            .And.DoesNotContain("javascript:")
            .And.DoesNotContain("data:")
            .And.DoesNotContain("evil.example");
    }

    [Test]
    public async Task Results_ControlCharactersInQuery_DoNotBreakMarkup()
    {
        var html = await Render(Results("a\u0001b\u202e<b>", items: [], total: 0, pages: 0));

        _ = await Assert.That(html).DoesNotContain("<b>").And.Contains("&lt;b&gt;");
    }

    [Test]
    public async Task Results_MarkOnlyForMatches()
    {
        var html = await Render(Results(items: [Item()], total: 1));

        _ = await Assert.That(html).Contains("A <mark>match</mark> here");
    }

    [Test]
    public async Task SearchComponents_HaveNoInlineScriptOrStyle()
    {
        var form = await ThemeRender.SlotAsync(typeof(SearchForm), new SearchFormModel("/search", "x"));
        var results = await Render(Results(state: SearchIndexState.Building));
        foreach (var html in new[] { form, results })
        {
            _ = await Assert
                .That(html)
                .DoesNotContain("<script")
                .And.DoesNotContain(" style=")
                .And.DoesNotContain(" onclick")
                .And.DoesNotContain("javascript:");
        }
    }
}
