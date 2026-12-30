namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using static ReadingAidsHost;

public class ReadingAidsTests
{
    private static async Task<(RoutingHost Host, ModelSink Sink)> RenderedAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = await StartAsync(ct: ct);
        var response = await host.GetAsync(path, cancellationToken: ct);
        _ = await Assert.That(response.Status).IsEqualTo(200);
        return (host, host.Sink());
    }

    // ---- table of contents ----

    [Test]
    public async Task Toc_OfAPost_ListsTheHeadingsOfLevel2To4_FlatInDocumentOrder_IncludingDirectives(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var (host, sink) = await RenderedAsync("/posts/alpha", ct);
        await using var scope = host;

        var toc = sink.Post("Alpha").Aids.Toc;

        _ = await Assert.That(toc).IsNotNull();
        _ = await Assert
            .That(string.Join("|", toc!.Entries.Select(e => $"{e.Level}:{e.Id}:{e.Text}")))
            .IsEqualTo(
                "2:first-topic:First topic|3:sub-topic:Sub topic|4:deep-topic:Deep topic|2:first-topic-1:First topic"
                    + "|2:in-a-note:In a note|2:last-topic-more:Last topic & more"
            );
    }

    [Test]
    public async Task Toc_Text_GoesIntoTheModelUnencoded_AndIsEncodedByTheTemplate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post(
                "xss",
                "Xss",
                1,
                "## A \\<script\\>alert(1)\\</script\\> b\n\n## Second \\<img src=x onerror=alert(1)\\>\n\n## Raw <script>alert(2)</script> <img src=x onerror=alert(3)> heading\n",
                ("showToc", true)
            ),
        };
        await using var host = await StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/posts/xss", cancellationToken: ct);

        var entries = host.Sink().Post("Xss").Aids.Toc!.Entries;
        _ = await Assert.That(entries.Select(e => e.Text).Any(t => t.Contains('<', StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(response.Body).Contains("class=\"toc\"");
        var toc = response.Body[response.Body.IndexOf("class=\"toc\"", StringComparison.Ordinal)..];
        toc = toc[..toc.IndexOf("</nav>", StringComparison.Ordinal)];
        _ = await Assert.That(toc).DoesNotContain("<script").And.DoesNotContain("<img");
        _ = await Assert.That(toc).Contains("&lt;");
    }

    [Test]
    public async Task Toc_IsOptIn_AndNeedsAtLeastTwoEntries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("off", "Off", 1, "## One\n\n## Two\n"),
            Post("one", "One", 2, "## Only\n", ("showToc", true)),
            Post("none", "None", 3, "no headings", ("showToc", true)),
            Post("on", "On", 4, "## One\n\n### Two\n", ("showToc", true)),
            Post("no", "No", 5, "## One\n\n## Two\n", ("showToc", false)),
        };
        await using var host = await StartAsync(pages, ct: ct);

        foreach (var slug in new[] { "off", "one", "none", "on", "no" })
        {
            _ = await host.GetAsync($"/posts/{slug}", cancellationToken: ct);
        }

        var sink = host.Sink();
        _ = await Assert.That(sink.Post("Off").Aids.Toc).IsNull();
        _ = await Assert.That(sink.Post("One").Aids.Toc).IsNull();
        _ = await Assert.That(sink.Post("None").Aids.Toc).IsNull();
        _ = await Assert.That(sink.Post("No").Aids.Toc).IsNull();
        _ = await Assert.That(sink.Post("On").Aids.Toc!.Entries.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Toc_OfAPage_ComesFromTheOwnShowToc_AndFromTheCascade(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            new SeedPage(
                "pages/docs/_index.md",
                "Docs",
                "",
                Meta(("cascade", new Dictionary<string, object?> { ["showToc"] = true }))
            ),
            new SeedPage("pages/docs/guide.md", "Guide", "## A\n\n## B\n"),
            new SeedPage("pages/docs/own-off.md", "Own off", "## A\n\n## B\n", Meta(("showToc", false))),
            new SeedPage("pages/plain.md", "Plain", "## A\n\n## B\n"),
            new SeedPage("pages/own-on.md", "Own on", "## A\n\n## B\n", Meta(("showToc", true))),
        };
        await using var host = await StartAsync(pages, ct: ct);

        foreach (var path in new[] { "/docs/guide", "/docs/own-off", "/plain", "/own-on" })
        {
            _ = await Assert.That((await host.GetAsync(path, cancellationToken: ct)).Status).IsEqualTo(200);
        }

        var sink = host.Sink();
        // The cascade reaches the page (verified here, as the owner asked).
        _ = await Assert.That(sink.Page("Guide").Toc!.Entries.Count).IsEqualTo(2);
        _ = await Assert.That(sink.Page("Own off").Toc).IsNull();
        _ = await Assert.That(sink.Page("Plain").Toc).IsNull();
        _ = await Assert.That(sink.Page("Own on").Toc!.Entries.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments("maybe")]
    [Arguments(3)]
    public async Task Toc_WithAnInvalidShowToc_HasNoTocAndAWarning(object value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[] { Post("bad", "Bad", 1, "## One\n\n## Two\n", ("showToc", value)) };
        await using var host = await StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/posts/bad", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(host.Sink().Post("Bad").Aids.Toc).IsNull();
        var entry = host.Entries("posts/bad.md").Single(e => e.Code == ContentDiagnosticCodes.InvalidShowToc);
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.Arguments.Values["file"]).IsEqualTo("posts/bad.md");
    }

    [Test]
    public async Task Toc_WithMoreThan100Entries_IsCutWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join("\n\n", Enumerable.Range(1, 130).Select(n => $"## Heading {n}"));
        await using var host = await StartAsync([Post("many", "Many", 1, body, ("showToc", true))], ct: ct);

        _ = await host.GetAsync("/posts/many", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("Many").Aids.Toc!.Entries.Count).IsEqualTo(100);
        var entry = host.Entries("posts/many.md")
            .Single(e => e.Code == ContentDiagnosticCodes.ReadingAidsLimitExceeded);
        _ = await Assert.That(entry.Arguments.Values["kind"]).IsEqualTo("toc");
        _ = await Assert.That(entry.Arguments.Values["limit"]).IsEqualTo("100");
    }

    // ---- reading time ----

    [Test]
    [Arguments(1, 1)]
    [Arguments(200, 1)]
    [Arguments(201, 2)]
    [Arguments(1000, 5)]
    public async Task ReadingTime_Is200WordsPerMinute_RoundedUp(int words, int minutes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = string.Join(" ", Enumerable.Repeat("word", words));
        await using var host = await StartAsync([Post("time", "Time", 1, text)], ct: ct);

        _ = await host.GetAsync("/posts/time", cancellationToken: ct);

        var model = host.Sink().Post("Time").Aids.ReadingTime;
        _ = await Assert.That(model!.Minutes).IsEqualTo(minutes);
        _ = await Assert.That(model.WordCount).IsEqualTo(words);
    }

    [Test]
    public async Task ReadingTime_CountsCode_AndIsMissingWithoutWords(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("code", "Code", 1, "```\none two three\n```\n"),
            Post("empty", "Empty", 2, string.Empty),
        };
        await using var host = await StartAsync(pages, ct: ct);

        _ = await host.GetAsync("/posts/code", cancellationToken: ct);
        _ = await host.GetAsync("/posts/empty", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("Code").Aids.ReadingTime!.WordCount).IsEqualTo(3);
        _ = await Assert.That(host.Sink().Post("Empty").Aids.ReadingTime).IsNull();
    }

    // ---- series ----

    [Test]
    public async Task Series_MembersAreTheVisiblePostsWithTheSameName_WithoutRegardToCaseAndSpaces(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, sink) = await RenderedAsync("/posts/alpha", ct);
        await using var scope = host;

        var series = sink.Post("Alpha").Aids.Series!;

        _ = await Assert.That(series.Name).IsEqualTo("Learning Rust");
        // seriesOrder first (Beta 1, Alpha 2), then the post without one; the draft, the scheduled post and the post in review are no members.
        _ = await Assert
            .That(string.Join("|", series.Entries.Select(e => $"{e.Title}:{e.Url}:{e.IsCurrent}")))
            .IsEqualTo("Beta:/posts/beta:False|Alpha:/posts/alpha:True|Delta:/posts/delta:False");
    }

    [Test]
    public async Task Series_ShowsTheNameAsWrittenInTheCurrentPost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/posts/beta", cancellationToken: ct);
        _ = await host.GetAsync("/posts/delta", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("Beta").Aids.Series!.Name).IsEqualTo("learning rust");
        _ = await Assert.That(host.Sink().Post("Delta").Aids.Series!.Name).IsEqualTo("LEARNING RUST");
    }

    [Test]
    public async Task Series_WithOneMember_GivesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("solo", "Solo", 1, "x", ("series", "Only one")),
            Post("hidden", "Hidden", 2, "x", ("series", "Only one"), ("draft", true)),
        };
        await using var host = await StartAsync(pages, ct: ct);

        _ = await host.GetAsync("/posts/solo", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("Solo").Aids.Series).IsNull();
    }

    [Test]
    public async Task Series_Order_IsSeriesOrder_ThenDateAscending_ThenPath_WithoutOrderLast(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("e", "E", 1, "x", ("series", "S")),
            Post("d", "D", 1, "x", ("series", "S")),
            Post("c", "C", 5, "x", ("series", "S"), ("seriesOrder", 1)),
            Post("b", "B", 3, "x", ("series", "S"), ("seriesOrder", 1)),
            Post("a", "A", 9, "x", ("series", "S"), ("seriesOrder", -4)),
        };
        await using var host = await StartAsync(pages, ct: ct);

        _ = await host.GetAsync("/posts/a", cancellationToken: ct);

        _ = await Assert
            .That(string.Join("", host.Sink().Post("A").Aids.Series!.Entries.Select(e => e.Title)))
            .IsEqualTo("ABCDE");
    }

    [Test]
    public async Task Series_WithInvalidValues_IsDropped_WithAWarning_AndNeverAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("name", "NameBad", 1, "x", ("series", new string('x', 101))),
            Post("order", "OrderBad", 2, "x", ("series", "S"), ("seriesOrder", "first")),
            Post("fine", "Fine", 3, "x", ("series", "S")),
        };
        await using var host = await StartAsync(pages, ct: ct);

        var name = await host.GetAsync("/posts/name", cancellationToken: ct);
        var order = await host.GetAsync("/posts/order", cancellationToken: ct);
        var fine = await host.GetAsync("/posts/fine", cancellationToken: ct);

        _ = await Assert.That(name.Status).IsEqualTo(200);
        _ = await Assert.That(order.Status).IsEqualTo(200);
        _ = await Assert.That(fine.Status).IsEqualTo(200);
        var sink = host.Sink();
        _ = await Assert.That(sink.Post("NameBad").Aids.Series).IsNull();
        _ = await Assert.That(sink.Post("OrderBad").Aids.Series).IsNull();
        _ = await Assert.That(sink.Post("Fine").Aids.Series).IsNull();
        var first = host.Entries("posts/name.md").Single(e => e.Code == ContentDiagnosticCodes.InvalidSeries);
        _ = await Assert.That(first.Arguments.Values["kind"]).IsEqualTo("name");
        _ = await Assert.That(first.Arguments.Values["limit"]).IsEqualTo("100");
        var second = host.Entries("posts/order.md").Single(e => e.Code == ContentDiagnosticCodes.InvalidSeries);
        _ = await Assert.That(second.Arguments.Values["kind"]).IsEqualTo("order");
    }

    // ---- previous / next ----

    [Test]
    public async Task Navigation_IsByTheSortFieldAscending_PreviousIsEarlier_NextIsLater(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        foreach (var slug in new[] { "alpha", "gamma", "broken" })
        {
            _ = await host.GetAsync($"/posts/{slug}", cancellationToken: ct);
        }

        var sink = host.Sink();
        // The collection is sorted newest first; previous/next still read the dates ascending.
        _ = await Assert.That(sink.Post("Alpha").Aids.Navigation!.Previous).IsNull();
        _ = await Assert.That(sink.Post("Alpha").Aids.Navigation!.Next!.Title).IsEqualTo("Beta");
        _ = await Assert.That(sink.Post("Gamma").Aids.Navigation!.Previous!.Title).IsEqualTo("Beta");
        _ = await Assert.That(sink.Post("Gamma").Aids.Navigation!.Next!.Title).IsEqualTo("Delta");
        _ = await Assert.That(sink.Post("Gamma").Aids.Navigation!.Next!.Url.OriginalString).IsEqualTo("/posts/delta");
        // The draft, the scheduled post and the one in review are skipped; the post with an invalid series is still there.
        _ = await Assert.That(sink.Post("Broken").Aids.Navigation!.Previous!.Title).IsEqualTo("Delta");
        _ = await Assert.That(sink.Post("Broken").Aids.Navigation!.Next).IsNull();
    }

    [Test]
    public async Task Navigation_OfTheOnlyPost_IsMissing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([Post("one", "One", 1, "x")], ct: ct);

        _ = await host.GetAsync("/posts/one", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("One").Aids.Navigation).IsNull();
    }

    [Test]
    public async Task Navigation_FollowsAnAscendingOrderCollection_ByOrderField(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        CollectionDefinition[] collections =
        [
            new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout", ListingPlaces.Footer),
            new(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                new ContentSort(ContentSortField.Title, SortDirection.Descending),
                "PostLayout",
                ListingPlaces.None,
                2
            ),
        ];
        var pages = new[] { Post("c", "Cherry", 1, "x"), Post("a", "Apple", 2, "x"), Post("b", "Banana", 3, "x") };
        await using var host = await StartAsync(pages, collections, ct: ct);

        _ = await host.GetAsync("/posts/b", cancellationToken: ct);

        var navigation = host.Sink().Post("Banana").Aids.Navigation!;
        _ = await Assert.That(navigation.Previous!.Title).IsEqualTo("Apple");
        _ = await Assert.That(navigation.Next!.Title).IsEqualTo("Cherry");
    }

    // ---- related posts ----

    [Test]
    public async Task Related_AreRankedBySharedTags_ThenNewest_NeverSelf_NeverHidden_NeverOtherCollections(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var (host, sink) = await RenderedAsync("/posts/alpha", ct);
        await using var scope = host;

        var related = sink.Post("Alpha").Aids.RelatedPosts!;

        // Delta shares two tags; then one tag each, newest first: Broken (day 8), Gamma (day 3), Beta (day 2) is cut off.
        _ = await Assert
            .That(string.Join("|", related.Posts.Select(p => $"{p.Title}:{p.Url}")))
            .IsEqualTo("Delta:/posts/delta|Broken:/posts/broken|Gamma:/posts/gamma");
    }

    [Test]
    public async Task Related_WithoutSharedTags_AreMissing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("x", "X", 1, "x", ("tags", L("one"))),
            Post("y", "Y", 2, "x", ("tags", L("two"))),
            Post("z", "Z", 3, "x"),
        };
        await using var host = await StartAsync(pages, ct: ct);

        _ = await host.GetAsync("/posts/x", cancellationToken: ct);
        _ = await host.GetAsync("/posts/z", cancellationToken: ct);

        _ = await Assert.That(host.Sink().Post("X").Aids.RelatedPosts).IsNull();
        _ = await Assert.That(host.Sink().Post("Z").Aids.RelatedPosts).IsNull();
    }

    [Test]
    public async Task Related_OnlyTheFirstTenTags_AreUsed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var tags = Enumerable.Range(1, 11).Select(n => $"t{n:00}").Cast<object?>().ToList();
        var pages = new[]
        {
            Post("main", "Main", 1, "x", ("tags", tags)),
            Post("first", "First", 2, "x", ("tags", L("t01"))),
            Post("eleventh", "Eleventh", 3, "x", ("tags", L("t11"))),
        };
        await using var host = await StartAsync(pages, ct: ct);

        _ = await host.GetAsync("/posts/main", cancellationToken: ct);

        _ = await Assert
            .That(string.Join("|", host.Sink().Post("Main").Aids.RelatedPosts!.Posts.Select(p => p.Title)))
            .IsEqualTo("First");
    }

    // ---- languages ----

    [Test]
    public async Task EveryAid_ReadsOneCollectionInOneLanguageOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[]
        {
            Post("one", "One", 1, "x", ("tags", L("news")), ("series", "S")),
            Post("two", "Two", 2, "x", ("tags", L("news")), ("series", "S")),
            new SeedPage(
                "de/posts/eins.md",
                "Eins",
                "x",
                Meta(("tags", L("news")), ("series", "S")),
                StandardSite.Day.AddDays(1)
            ),
            new SeedPage(
                "de/posts/zwei.md",
                "Zwei",
                "x",
                Meta(("tags", L("news")), ("series", "S")),
                StandardSite.Day.AddDays(2)
            ),
            new SeedPage(
                "de/posts/drei.md",
                "Drei",
                "x",
                Meta(("tags", L("news")), ("series", "S")),
                StandardSite.Day.AddDays(3)
            ),
        };
        await using var host = await StartAsync(pages, languages: LocalizedSite.Languages, ct: ct);

        _ = await host.GetAsync("/posts/two", cancellationToken: ct);
        _ = await host.GetAsync("/de/posts/zwei", cancellationToken: ct);

        var english = host.Sink().Post("Two").Aids;
        _ = await Assert.That(english.Navigation!.Previous!.Url.OriginalString).IsEqualTo("/posts/one");
        _ = await Assert.That(english.Navigation!.Next).IsNull();
        _ = await Assert.That(string.Join("|", english.Series!.Entries.Select(e => e.Title))).IsEqualTo("One|Two");
        _ = await Assert.That(string.Join("|", english.RelatedPosts!.Posts.Select(p => p.Title))).IsEqualTo("One");
        var german = host.Sink().Post("Zwei").Aids;
        _ = await Assert.That(german.Navigation!.Previous!.Url.OriginalString).IsEqualTo("/de/posts/eins");
        _ = await Assert.That(german.Navigation!.Next!.Url.OriginalString).IsEqualTo("/de/posts/drei");
        _ = await Assert
            .That(string.Join("|", german.Series!.Entries.Select(e => e.Title)))
            .IsEqualTo("Eins|Zwei|Drei");
        _ = await Assert.That(string.Join("|", german.RelatedPosts!.Posts.Select(p => p.Title))).IsEqualTo("Drei|Eins");
    }

    // ---- limits ----

    [Test]
    public async Task Collection_Of5000Posts_HasSeriesAndNavigation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Many(5_000), ct: ct);

        _ = await host.GetAsync("/posts/p0002", cancellationToken: ct);

        var aids = host.Sink().Post("P0002").Aids;
        _ = await Assert.That(aids.Navigation!.Previous!.Title).IsEqualTo("P0001");
        _ = await Assert.That(aids.Series!.Entries.Count).IsEqualTo(5_000);
        _ = await Assert
            .That(host.Entries("posts/p0002.md").Any(e => e.Code == ContentDiagnosticCodes.ReadingAidsLimitExceeded))
            .IsFalse();
    }

    [Test]
    public async Task Collection_Of5001Posts_HasNoSeriesAndNoNavigation_WithAWarning_ButKeepsTheRest(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Many(5_001), ct: ct);

        var response = await host.GetAsync("/posts/p0002", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var aids = host.Sink().Post("P0002").Aids;
        _ = await Assert.That(aids.Series).IsNull();
        _ = await Assert.That(aids.Navigation).IsNull();
        _ = await Assert.That(aids.ReadingTime).IsNotNull();
        _ = await Assert.That(aids.RelatedPosts).IsNotNull();
        var entry = host.Entries("posts/p0002.md")
            .Single(e => e.Code == ContentDiagnosticCodes.ReadingAidsLimitExceeded);
        _ = await Assert.That(entry.Arguments.Values["kind"]).IsEqualTo("collection");
        _ = await Assert.That(entry.Arguments.Values["collection"]).IsEqualTo("posts");
        _ = await Assert.That(entry.Arguments.Values["limit"]).IsEqualTo("5000");
    }

    private static List<SeedPage> Many(int count) =>
        [
            .. Enumerable
                .Range(1, count)
                .Select(n =>
                    Post(
                        $"p{n:0000}",
                        $"P{n:0000}",
                        n,
                        "some words here",
                        ("tags", L("shared")),
                        ("series", "Big series")
                    )
                ),
        ];

    // ---- invalidation ----

    [Test]
    public async Task Publishing_AnotherPost_UpdatesTheNeighbourPage_ThroughTheRealHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(start);
        // The collection is not listed in a menu, so only the collection tag of the post page can drop it.
        var collections = StandardSite.Collections(posts: ListingPlaces.None);
        var pages = new[]
        {
            Post("first", "First", 1, "x"),
            Post("second", "Second", 2, "x"),
            Post("third", "Third", 3, "x", ("publishAt", "2027-03-01T09:00:00Z")),
        };
        await using var host = await StartAsync(
            pages,
            collections,
            services: s => s.AddSingleton<TimeProvider>(clock),
            ct: ct
        );

        var before = await host.GetAsync("/posts/second", cancellationToken: ct);
        clock.Advance(TimeSpan.FromHours(1));
        var deadline = DateTime.UtcNow.AddSeconds(20);
        RoutingResponse after;
        do
        {
            await Task.Delay(25, ct);
            after = await host.GetAsync("/posts/second", cancellationToken: ct);
        } while (!after.Body.Contains("/posts/third", StringComparison.Ordinal) && DateTime.UtcNow < deadline);

        _ = await Assert.That(before.Body).DoesNotContain("/posts/third");
        _ = await Assert.That(after.Body).Contains("rel=\"next\" href=\"/posts/third\"");
    }

    // ---- preview ----

    [Test]
    public async Task PreviewOfADraft_HasOnlyTheTocAndTheReadingTime(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages =
        [
            .. Posts(),
            Post(
                "wip",
                "Work in progress",
                9,
                "## One\n\n## Two\n\nsome words",
                ("draft", true),
                ("showToc", true),
                ("tags", L("rust", "web")),
                ("series", "Learning Rust")
            ),
        ];
        await using var host = await StartWithPreviewAsync(pages, ct);

        var response = await host.GetAsync(
            "/posts/wip",
            headers: h => h[Preview.TestPreviewAuthorizer.Header] = "1",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var aids = host.Sink().Post("Work in progress").Aids;
        _ = await Assert.That(aids.Toc!.Entries.Count).IsEqualTo(2);
        _ = await Assert.That(aids.ReadingTime).IsNotNull();
        _ = await Assert.That(aids.Series).IsNull();
        _ = await Assert.That(aids.Navigation).IsNull();
        _ = await Assert.That(aids.RelatedPosts).IsNull();
    }

    // ---- replacing one slot ----

    [Test]
    public async Task ReplacingOneSlot_ChangesOnlyThatAid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(more: r => r.Use<ReadingTime, ReplacementReadingTime>(), ct: ct);

        var response = await host.GetAsync("/posts/alpha", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("class=\"replaced-reading-time\"");
        _ = await Assert.That(response.Body).DoesNotContain("class=\"reading-time\"");
        _ = await Assert
            .That(response.Body)
            .Contains("class=\"toc\"")
            .And.Contains("class=\"series\"")
            .And.Contains("class=\"post-nav\"")
            .And.Contains("class=\"related\"");
    }

    [Test]
    public async Task WithoutAnyComponent_AllAidsAreOptional_AndThePageStillRenders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            Posts(),
            null,
            s => s.AddSingleton<ModelSink>(),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/posts/alpha", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
    }

    // ---- robustness and cost ----

    [Test]
    public async Task AFailingAid_IsLeftOut_AndTheOthersAndThePageStay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        // A related candidate that is not in the collection snapshot is read from the store (here a page of another
        // collection that shares the tags); the page itself and the other aids do not read it.
        host.Parts.CountingStore.Fault = path =>
            path.Value == "pages/tagged.md" ? new InvalidOperationException("store down for one item") : null;

        var response = await host.GetAsync("/posts/alpha", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var aids = host.Sink().Post("Alpha").Aids;
        _ = await Assert.That(aids.RelatedPosts).IsNull();
        _ = await Assert.That(aids.Series).IsNotNull();
        _ = await Assert.That(aids.Navigation).IsNotNull();
        _ = await Assert.That(aids.ReadingTime).IsNotNull();
        _ = await Assert.That(aids.Toc).IsNotNull();
        _ = await Assert
            .That(host.Parts.Logs.Entries.Any(e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning))
            .IsTrue();
    }

    [Test]
    public async Task TheMembers_AreComputedOncePerCollectionAndLanguage_AndDroppedOnAChange(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/posts/alpha", cancellationToken: ct);
        var afterFirst = host.Parts.CountingStore.Queries;
        _ = await host.GetAsync("/posts/beta", cancellationToken: ct);
        _ = await host.GetAsync("/posts/gamma", cancellationToken: ct);
        var afterOthers = host.Parts.CountingStore.Queries;
        var item = (await host.Parts.Store.GetAsync(new ContentPath("posts/gamma.md"), ct))!;
        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = item.Id,
                Path = item.Path,
                Kind = ChangeKind.Updated,
                Version = item.Version,
            },
            ct
        );
        var delta = await host.GetAsync("/posts/delta", cancellationToken: ct);

        _ = await Assert.That(delta.Status).IsEqualTo(200);
        _ = await Assert.That(afterFirst).IsGreaterThan(0);
        _ = await Assert.That(afterOthers).IsEqualTo(afterFirst);
        _ = await Assert.That(host.Parts.CountingStore.Queries).IsGreaterThan(afterOthers);
    }

    // ---- model snapshots ----

    private static async Task<PostModel> AlphaAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/posts/alpha", cancellationToken: ct);
        return host.Sink().Post("Alpha");
    }

    [Test]
    public async Task PageTocModel_MatchesSnapshot(CancellationToken ct) =>
        _ = await Verify((await AlphaAsync(ct)).Aids.Toc);

    [Test]
    public async Task ReadingTimeModel_MatchesSnapshot(CancellationToken ct) =>
        _ = await Verify((await AlphaAsync(ct)).Aids.ReadingTime);

    [Test]
    public async Task RelatedPostsModel_MatchesSnapshot(CancellationToken ct) =>
        _ = await Verify((await AlphaAsync(ct)).Aids.RelatedPosts);

    [Test]
    public async Task SeriesNavigationModel_MatchesSnapshot(CancellationToken ct) =>
        _ = await Verify((await AlphaAsync(ct)).Aids.Series);

    [Test]
    public async Task PostNavigationModel_MatchesSnapshot(CancellationToken ct) =>
        _ = await Verify((await AlphaAsync(ct)).Aids.Navigation);
}
