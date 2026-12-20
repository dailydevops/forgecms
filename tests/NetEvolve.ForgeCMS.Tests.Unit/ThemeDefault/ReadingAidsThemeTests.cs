namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

public partial class ReadingAidsThemeTests
{
    private const string Hostile = "<script>alert(1)</script> \"q\" & <img src=x onerror=alert(2)>";

    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static Uri Path(string path) => new(path, UriKind.Relative);

    private static PageTocModel Toc() =>
        new(
            [
                new TocEntry("intro", "Intro", 2),
                new TocEntry("setup", "Setup", 3),
                new TocEntry("details", "Details", 4),
                new TocEntry("usage", "Usage", 2),
            ]
        );

    private static SeriesNavigationModel Series() =>
        new(
            "Learning Rust",
            [
                new SeriesEntry("Part one", Path("/posts/one"), false),
                new SeriesEntry("Part two", Path("/posts/two"), true),
                new SeriesEntry("Part three", Path("/posts/three"), false),
            ]
        );

    private static RelatedPostsModel Related() =>
        new(
            [
                new PostCardModel(Path("/posts/a"), "Post A", Date, "Summary A."),
                new PostCardModel(Path("/posts/b"), "Post B", null, string.Empty),
            ]
        );

    private static PostNavigationModel Navigation() =>
        new(new NavigationItem("Older post", Path("/posts/old")), new NavigationItem("Newer post", Path("/posts/new")));

    private static ReadingAidsModel AllAids() =>
        new()
        {
            Toc = Toc(),
            ReadingTime = new ReadingTimeModel(5, 1000),
            RelatedPosts = Related(),
            Series = Series(),
            Navigation = Navigation(),
        };

    [Test]
    public async Task PageToc_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(PageToc), Toc()), "html");

    [Test]
    public async Task ReadingTime_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(ReadingTime), new ReadingTimeModel(5, 1000)), "html");

    [Test]
    public async Task RelatedPosts_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(RelatedPosts), Related()), "html");

    [Test]
    public async Task SeriesNavigation_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(SeriesNavigation), Series()), "html");

    [Test]
    public async Task PostNavigation_MatchesSnapshot() =>
        _ = await Verify(await ThemeRender.SlotAsync(typeof(PostNavigation), Navigation()), "html");

    [Test]
    public async Task PostNavigation_OneSideOnly_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(PostNavigation),
                new PostNavigationModel(null, new NavigationItem("Newer post", Path("/posts/new")))
            ),
            "html"
        );

    [Test]
    public async Task PostLayout_WithAllAids_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(PostLayout),
                new PostModel("First post", Date, ThemeRender.Text("Body")) { Aids = AllAids() }
            ),
            "html"
        );

    [Test]
    public async Task PageLayout_WithToc_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(PageLayout),
                new PageModel("About", ThemeRender.Text("Body")) { Toc = Toc() }
            ),
            "html"
        );

    [Test]
    public async Task EmptyModels_RenderNothing()
    {
        ForgeModel[] models =
        [
            new PageTocModel([]),
            new RelatedPostsModel([]),
            new SeriesNavigationModel("S", []),
            new PostNavigationModel(null, null),
        ];
        Type[] slots = [typeof(PageToc), typeof(RelatedPosts), typeof(SeriesNavigation), typeof(PostNavigation)];

        for (var i = 0; i < slots.Length; i++)
        {
            _ = await Assert.That(await ThemeRender.SlotAsync(slots[i], models[i])).IsEqualTo(string.Empty);
        }
    }

    [Test]
    public async Task Layouts_WithoutAids_RenderNoAidContainer()
    {
        var post = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("First post", Date, ThemeRender.Text("Body"))
        );
        var page = await ThemeRender.SlotAsync(typeof(PageLayout), new PageModel("About", ThemeRender.Text("Body")));

        foreach (var html in new[] { post, page })
        {
            _ = await Assert
                .That(html)
                .DoesNotContain("<nav")
                .And.DoesNotContain("forge-reading-time")
                .And.DoesNotContain("forge-related");
        }
    }

    [Test]
    public async Task PostLayout_PutsTheAidsInOrder_AndEveryNavigationHasItsOwnName()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("First post", Date, ThemeRender.Text("Body")) { Aids = AllAids() }
        );

        var markers = new[]
        {
            "<h1>",
            "forge-reading-time",
            "forge-series",
            "forge-toc",
            "forge-content",
            "forge-post-nav",
            "forge-related",
        };
        var positions = markers.Select(m => html.IndexOf(m, StringComparison.Ordinal)).ToList();
        _ = await Assert.That(positions).IsEquivalentTo(positions.Order().ToList()).And.DoesNotContain(-1);

        var names = AriaLabel().Matches(html).Select(m => m.Groups[1].Value).ToList();
        _ = await Assert
            .That(names)
            .IsEquivalentTo(["Series", "Table of contents", "Previous and next posts", "Related posts"]);
        _ = await Assert.That(names.Distinct().Count()).IsEqualTo(names.Count);
    }

    [Test]
    public async Task Components_EncodeEveryValue()
    {
        var toc = await ThemeRender.SlotAsync(
            typeof(PageToc),
            new PageTocModel([new TocEntry("a\"b", Hostile, 2), new TocEntry("c", Hostile, 3)])
        );
        var series = await ThemeRender.SlotAsync(
            typeof(SeriesNavigation),
            new SeriesNavigationModel(
                Hostile,
                [new SeriesEntry(Hostile, Path("/posts/one"), false), new SeriesEntry(Hostile, Path("/p"), true)]
            )
        );
        var related = await ThemeRender.SlotAsync(
            typeof(RelatedPosts),
            new RelatedPostsModel([new PostCardModel(Path("/posts/a"), Hostile, Date, Hostile)])
        );
        var navigation = await ThemeRender.SlotAsync(
            typeof(PostNavigation),
            new PostNavigationModel(
                new NavigationItem(Hostile, Path("/posts/a")),
                new NavigationItem(Hostile, new Uri("javascript:alert(1)"))
            )
        );

        foreach (var html in new[] { toc, series, related, navigation })
        {
            _ = await Assert
                .That(html)
                .DoesNotContain("<script")
                .And.DoesNotContain("<img")
                .And.DoesNotContain("javascript:")
                .And.Contains("&lt;script&gt;");
        }
    }

    [Test]
    public async Task PageToc_NestsByLevel_AndSkipsEntriesWithoutIdOrText()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(PageToc),
            new PageTocModel(
                [
                    new TocEntry("", "No id", 2),
                    new TocEntry("blank", "  ", 2),
                    new TocEntry("a", "A", 3),
                    new TocEntry("b", "B", 2),
                ]
            )
        );

        // A level 3 entry first: it is a root; the level 2 entry after it is a root as well, nothing is nested.
        _ = await Assert.That(html).DoesNotContain("No id").And.DoesNotContain("blank");
        _ = await Assert.That(Regex.Matches(html, "<ul>").Count).IsEqualTo(1);
    }

    [Test]
    public async Task SeriesNavigation_MarksOnlyTheCurrentEntry()
    {
        var html = await ThemeRender.SlotAsync(typeof(SeriesNavigation), Series());

        _ = await Assert.That(Regex.Matches(html, "aria-current=\"page\"").Count).IsEqualTo(1);
        _ = await Assert.That(html).Contains("aria-current=\"page\">Part two<");
    }

    [Test]
    public async Task OneReplacedSlot_OthersKeepTheDefault()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("First post", Date, ThemeRender.Text("Body")) { Aids = AllAids() },
            s =>
                _ = s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<ReadingTime, ReplacedReadingTime>())
                )
        );

        _ = await Assert.That(html).Contains("replaced-reading-time").And.DoesNotContain("forge-reading-time");
        _ = await Assert
            .That(html)
            .Contains("forge-series")
            .And.Contains("forge-toc")
            .And.Contains("forge-related")
            .And.Contains("forge-post-nav");
    }

    [Test]
    public async Task NewStyles_UseOnlyThemeVariables_AndNoInlineStyleIsRendered()
    {
        var css = await File.ReadAllTextAsync(System.IO.Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "theme.css"));
        var rules = Regex
            .Matches(css, @"(?<sel>[^{}]*\.forge-(?:toc|series|post-nav|related|reading-time|aid-title)[^{}]*)\{(?<body>[^}]*)\}")
            .ToList();

        _ = await Assert.That(rules.Count).IsGreaterThanOrEqualTo(4);
        foreach (Match rule in rules)
        {
            _ = await Assert.That(rule.Groups["body"].Value).DoesNotContain("#").Because(rule.Groups["sel"].Value);
        }

        var html = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("First post", Date, ThemeRender.Text("Body")) { Aids = AllAids() }
        );
        _ = await Assert.That(html).DoesNotContain("style=").And.DoesNotContain("<script");
    }

    [GeneratedRegex("aria-label=\"([^\"]*)\"")]
    private static partial Regex AriaLabel();

    private sealed class ReplacedReadingTime : ReadingTime
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            ArgumentNullException.ThrowIfNull(builder);
            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "class", "replaced-reading-time");
            builder.AddContent(2, Model.Minutes);
            builder.CloseElement();
        }
    }
}
