namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

public class SiteConfigurationTests
{
    private static CollectionDefinition Collection(string name = "posts", string pattern = "/posts/{slug}") =>
        new(name, "content/posts", new UrlPattern(pattern), null, "PageLayout");

    [Test]
    [Arguments("", "f", "PageLayout")]
    [Arguments(" ", "f", "PageLayout")]
    [Arguments("n", "/f", "PageLayout")]
    [Arguments("n", "f\\g", "PageLayout")]
    [Arguments("n", "", "PageLayout")]
    [Arguments("n", "f", "")]
    public async Task Collection_InvalidArguments_Throws(string name, string folder, string slot) =>
        _ = await Assert
            .That(() => new CollectionDefinition(name, folder, new UrlPattern("/{path}"), null, slot))
            .Throws<ArgumentException>();

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(101)]
    public async Task Collection_PageSizeOutOfRange_Throws(int pageSize) =>
        _ = await Assert
            .That(() => new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pageSize: pageSize))
            .Throws<ArgumentOutOfRangeException>();

    [Test]
    [Arguments(1)]
    [Arguments(100)]
    public async Task Collection_PageSizeBounds_AreValid(int pageSize)
    {
        var c = new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pageSize: pageSize);
        _ = await Assert.That(c.PageSize).IsEqualTo(pageSize);
    }

    [Test]
    public async Task Collection_Defaults()
    {
        var c = new CollectionDefinition("posts", "content/posts", new UrlPattern("/posts/{slug}"), null, "PageLayout");
        _ = await Assert.That(c.Name).IsEqualTo("posts");
        _ = await Assert.That(c.UrlPattern.Value).IsEqualTo("/posts/{slug}");
        _ = await Assert.That(c.Folder).IsEqualTo("content/posts");
        _ = await Assert.That(c.Sort).IsNull();
        _ = await Assert.That(c.DefaultSlot).IsEqualTo("PageLayout");
        _ = await Assert.That(c.Listed).IsEqualTo(ListingPlaces.None);
        _ = await Assert.That(c.PageSize).IsEqualTo(CollectionDefinition.DefaultPageSize);
        _ = await Assert.That(c.PagingStyle).IsEqualTo(PagingStyle.Path);
        _ = await Assert.That(c.PagingSegment).IsEqualTo("page");
    }

    [Test]
    public async Task Collection_QueryStyleAndCustomSegment_AreKept()
    {
        var query = new CollectionDefinition(
            "n",
            "f",
            new UrlPattern("/{path}"),
            null,
            "s",
            pagingStyle: PagingStyle.Query
        );
        var path = new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pagingSegment: "seite");
        _ = await Assert.That(query.PagingStyle).IsEqualTo(PagingStyle.Query);
        _ = await Assert.That(path.PagingSegment).IsEqualTo("seite");
    }

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("a b")]
    [Arguments("a\tb")]
    [Arguments("a/b")]
    [Arguments("/")]
    [Arguments("a\\b")]
    [Arguments(".")]
    [Arguments("..")]
    [Arguments("a?b")]
    [Arguments("a#b")]
    [Arguments("a%b")]
    [Arguments("a<b")]
    [Arguments("a>b")]
    [Arguments("a\"b")]
    [Arguments("a'b")]
    [Arguments("a&b")]
    [Arguments("a\u0001b")]
    [Arguments("a\u007Fb")]
    public async Task Collection_InvalidPagingSegment_Throws(string segment) =>
        _ = await Assert
            .That(() =>
                new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pagingSegment: segment)
            )
            .Throws<ArgumentException>();

    [Test]
    public async Task Collection_NullPagingSegment_Throws() =>
        _ = await Assert
            .That(() => new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pagingSegment: null!))
            .Throws<ArgumentException>();

    [Test]
    public async Task Collection_UndefinedListingBits_Throws() =>
        _ = await Assert
            .That(() =>
                new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", listed: (ListingPlaces)8)
            )
            .Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task Collection_UndefinedPagingStyle_Throws() =>
        _ = await Assert
            .That(() =>
                new CollectionDefinition("n", "f", new UrlPattern("/{path}"), null, "s", pagingStyle: (PagingStyle)99)
            )
            .Throws<ArgumentException>();

    [Test]
    public async Task Collection_AllValues()
    {
        var sort = new ContentSort(ContentSortField.Date, SortDirection.Descending);
        var c = new CollectionDefinition(
            "posts",
            "p",
            new UrlPattern("/{path}"),
            sort,
            "s",
            ListingPlaces.Header | ListingPlaces.Sidebar,
            10
        );
        _ = await Assert.That(c.Sort).IsEqualTo(sort);
        _ = await Assert.That(c.Listed).IsEqualTo(ListingPlaces.Header | ListingPlaces.Sidebar);
        _ = await Assert.That(c.PageSize).IsEqualTo(10);
    }

    [Test]
    public async Task Site_DuplicateNames_Throws() =>
        _ = await Assert
            .That(() => new SiteConfiguration("T", new Uri("https://example.org"), [Collection(), Collection()]))
            .Throws<ArgumentException>();

    [Test]
    public async Task Site_NamesDifferingInCase_AreDistinct()
    {
        var site = new SiteConfiguration("T", new Uri("https://example.org"), [Collection("a"), Collection("A")]);
        _ = await Assert.That(site.Collections.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Site_NullArguments_Throw()
    {
        var u = new Uri("https://example.org");
        _ = await Assert.That(() => new SiteConfiguration(null!, u, [])).Throws<ArgumentException>();
        _ = await Assert.That(() => new SiteConfiguration("T", null!, [])).Throws<ArgumentNullException>();
        _ = await Assert.That(() => new SiteConfiguration("T", u, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Site_KeepsValuesAndUnknownSections()
    {
        var u = new Uri("https://example.org");
        var sections = new Dictionary<string, object?> { ["custom"] = 42 };
        var site = new SiteConfiguration("T", u, [Collection()], sections);
        _ = await Assert.That(site.Title).IsEqualTo("T");
        _ = await Assert.That(site.BaseUrl).IsEqualTo(u);
        _ = await Assert.That(site.Collections.Count).IsEqualTo(1);
        _ = await Assert.That(site.Sections["custom"]).IsEqualTo(42);
    }

    [Test]
    public async Task Site_SectionsDefaultEmpty() =>
        _ = await Assert
            .That(new SiteConfiguration("T", new Uri("https://example.org"), []).Sections.Count)
            .IsEqualTo(0);

    [Test]
    public async Task Language_DefaultsToEn() =>
        await Assert.That(new SiteConfiguration("T", new Uri("https://example.org"), []).Language).IsEqualTo("en");

    [Test]
    [Arguments("de")]
    [Arguments("en-US")]
    [Arguments("zh-Hant")]
    [Arguments("zh-Hant-TW")]
    [Arguments("es-419")]
    [Arguments("fil")]
    public async Task Language_ValidTag_IsKept(string tag) =>
        await Assert
            .That(new SiteConfiguration("T", new Uri("https://example.org"), [], null, tag).Language)
            .IsEqualTo(tag);

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("en_US")]
    [Arguments("e")]
    [Arguments("english")]
    [Arguments("en-")]
    [Arguments("en-US-")]
    [Arguments(" en")]
    [Arguments("en\n")]
    [Arguments("en\"")]
    [Arguments("en\" onload=\"x")]
    [Arguments("<en>")]
    [Arguments("en<US")]
    [Arguments("e1")]
    public async Task Language_InvalidTag_Throws(string tag) =>
        await Assert
            .That(() => new SiteConfiguration("T", new Uri("https://example.org"), [], null, tag))
            .Throws<ArgumentException>();

    [Test]
    public async Task Language_Null_Throws() =>
        await Assert
            .That(() => new SiteConfiguration("T", new Uri("https://example.org"), [], null, null!))
            .Throws<ArgumentException>();
}
