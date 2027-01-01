namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

public class PageCacheKeysTests
{
    private static readonly SiteConfiguration Site = new(
        "Site",
        new Uri("https://example.test/"),
        [
            new CollectionDefinition(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                null,
                "PostLayout",
                ListingPlaces.Header
            ),
            new CollectionDefinition("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout"),
        ]
    );

    private static PageRoute Page(string path, ContentId id) =>
        new(new ContentPath(path), id, "pages", new Dictionary<string, object?>(), false, null);

    private static SectionOverviewRoute Overview(string folder) => new("posts", new ContentPath(folder), "Posts", null);

    [Test]
    public async Task KeyOf_DependsOnlyOnTheRouteAndThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var id = ContentId.New();

        var one = PageCacheKeys.KeyOf(new ContentTarget(Page("pages/a.md", id), false));
        var same = PageCacheKeys.KeyOf(new ContentTarget(Page("pages/a.md", id), false));
        var other = PageCacheKeys.KeyOf(new ContentTarget(Page("pages/b.md", id), false));
        var firstPage = PageCacheKeys.KeyOf(new OverviewTarget(Overview("posts"), "/posts", 1, false));
        var secondPage = PageCacheKeys.KeyOf(new OverviewTarget(Overview("posts"), "/posts", 2, false));
        var viaOtherAddress = PageCacheKeys.KeyOf(new OverviewTarget(Overview("posts"), "/evil", 2, false));

        _ = await Assert.That(one).IsEqualTo(same);
        _ = await Assert.That(one).IsNotEqualTo(other);
        _ = await Assert.That(firstPage).IsNotEqualTo(secondPage);
        _ = await Assert.That(secondPage).IsEqualTo(viaOtherAddress);
        _ = await Assert.That(one).StartsWith("forge:page:");
    }

    [Test]
    public async Task KeyOf_NotFound_IsNeverCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageCacheKeys.KeyOf(new NotFoundTarget("/x"))).IsNull();
    }

    [Test]
    public async Task KeyOf_SeparatorsInNamesCannotCollide(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var a = new OverviewTarget(new SectionOverviewRoute("a:b", new ContentPath("c"), "t", null), "/", 1, false);
        var b = new OverviewTarget(new SectionOverviewRoute("a", new ContentPath("b:c"), "t", null), "/", 1, false);

        _ = await Assert.That(PageCacheKeys.KeyOf(a)).IsNotEqualTo(PageCacheKeys.KeyOf(b));
    }

    [Test]
    public async Task TagsOf_Page_CarriesItsIdTheListedCollectionsAndTheSectionFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var id = ContentId.New();

        var tags = PageCacheKeys.TagsOf(new ContentTarget(Page("pages/docs/a.md", id), false), Site);

        _ = await Assert
            .That(tags)
            .IsEquivalentTo([
                PageCacheKeys.All,
                PageCacheKeys.Collection("posts"),
                PageCacheKeys.Content(id),
                PageCacheKeys.Collection("pages"),
                PageCacheKeys.Section("pages/docs/_index.md"),
                PageCacheKeys.Section("pages/_index.md"),
                PageCacheKeys.Section("_index.md"),
            ]);
    }

    [Test]
    public async Task TagsOf_Overview_CarriesItsCollection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var tags = PageCacheKeys.TagsOf(new OverviewTarget(Overview("posts"), "/posts", 1, false), Site);

        _ = await Assert.That(tags).IsEquivalentTo([PageCacheKeys.All, PageCacheKeys.Collection("posts")]);
    }

    [Test]
    public async Task TagsOf_NotFound_CarriesOnlyTheGlobalTagAndTheMenus(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert
            .That(PageCacheKeys.TagsOf(new NotFoundTarget("/x"), Site))
            .IsEquivalentTo([PageCacheKeys.All, PageCacheKeys.Collection("posts")]);
    }

    [Test]
    public async Task Tags_EscapeTheNamesTheyAreBuiltFrom(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageCacheKeys.Collection("a*b,c")).IsEqualTo("forge:collection:a%2Ab%2Cc");
    }

    [Test]
    [Arguments("a.md", new[] { "_index.md" })]
    [Arguments("posts/a.md", new[] { "posts/_index.md", "_index.md" })]
    [Arguments("a/b/c/d.md", new[] { "a/b/c/_index.md", "a/b/_index.md", "a/_index.md", "_index.md" })]
    public async Task SectionFiles_WalkFromTheFolderToTheRoot(string path, string[] expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);

        _ = await Assert.That(PageCacheKeys.SectionFiles(path).ToArray()).IsEquivalentTo(expected);
    }

    [Test]
    public async Task TagsOf_APostPage_CarriesTheTagOfItsCollection_EvenIfThatCollectionIsNotListed(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var site = new SiteConfiguration(
            "Site",
            new Uri("https://example.test/"),
            [new("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout", ListingPlaces.None)]
        );
        var route = new PageRoute(
            new ContentPath("posts/a.md"),
            ContentId.New(),
            "posts",
            new Dictionary<string, object?>(),
            false,
            null
        );
        var slotted = route with { Metadata = new Dictionary<string, object?> { ["slot"] = "PageLayout" } };

        var post = PageCacheKeys.TagsOf(new ContentTarget(route, false), site);
        var overridden = PageCacheKeys.TagsOf(new ContentTarget(slotted, false), site);

        _ = await Assert.That(post).Contains(PageCacheKeys.Collection("posts"));
        _ = await Assert.That(overridden).Contains(PageCacheKeys.Collection("posts"));
    }

    [Test]
    public async Task TagsOf_APageOfAnUnlistedNonPostCollection_CarriesTheTagOfItsCollection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = new SiteConfiguration(
            "Site",
            new Uri("https://example.test/"),
            [new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout", ListingPlaces.None)]
        );
        var route = new PageRoute(
            new ContentPath("pages/docs/a.md"),
            ContentId.New(),
            "pages",
            new Dictionary<string, object?>(),
            false,
            null
        );

        var tags = PageCacheKeys.TagsOf(new ContentTarget(route, false), site);

        _ = await Assert.That(tags).Contains(PageCacheKeys.Collection("pages"));
    }

    [Test]
    [Arguments("tags")]
    [Arguments("categories")]
    public async Task TagsOf_APageWithTerms_CarriesTheTermCountsTag_BecauseItShowsTheirCounts(
        string key,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var route = new PageRoute(
            new ContentPath("posts/a.md"),
            ContentId.New(),
            "posts",
            new Dictionary<string, object?> { [key] = "dotnet" },
            false,
            null
        );

        var tags = PageCacheKeys.TagsOf(new ContentTarget(route, false), Site);

        _ = await Assert.That(tags).Contains(PageCacheKeys.TermCounts);
    }
}
