namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class FeedContractTests
{
    private static readonly Uri Site = new("https://example.test/");
    private static readonly Uri FeedUrl = new("https://example.test/feed.xml");
    private static readonly DateTimeOffset Date = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static FeedEntry Entry(string title = "T", string summary = "S") =>
        new(new Uri("https://example.test/p"), title, Date, summary);

    private static FeedModel Feed(string title = "F") =>
        new(FeedFormat.Atom, title, Site, FeedUrl, "en", Date, [Entry()]);

    [Test]
    public async Task FeedEntry_Defaults()
    {
        var entry = Entry();

        _ = await Assert.That(entry.Authors).IsEmpty();
        _ = await Assert.That(entry.Categories).IsEmpty();
        _ = await Assert.That(entry.Published).IsEqualTo(Date);
    }

    [Test]
    [Arguments("a\u0000b", "ab")]
    [Arguments("a\u0001\u001Fb", "ab")]
    [Arguments("a\u000Bb\u000Cc", "abc")]
    [Arguments("a\uFFFEb\uFFFFc", "abc")]
    [Arguments("a\uD800b", "ab")]
    [Arguments("a\uDC00b", "ab")]
    [Arguments("a\uD800", "a")]
    [Arguments("a\tb\nc\rd", "a\tb\nc\rd")]
    [Arguments("caf\u00E9 \uD83D\uDE00 end", "caf\u00E9 \uD83D\uDE00 end")]
    [Arguments("plain", "plain")]
    [Arguments("", "")]
    public async Task FeedEntry_Text_IsCleanedOnCreationAndWith(string input, string expected)
    {
        var created = Entry(input, input);
        var changed = Entry() with { Title = input, Summary = input };

        _ = await Assert.That(created.Title).IsEqualTo(expected);
        _ = await Assert.That(created.Summary).IsEqualTo(expected);
        _ = await Assert.That(changed.Title).IsEqualTo(expected);
        _ = await Assert.That(changed.Summary).IsEqualTo(expected);
    }

    [Test]
    public async Task FeedEntry_AuthorsAndCategories_AreCleaned()
    {
        var entry = Entry() with { Authors = ["Ja\u0000ne"], Categories = ["c\u0001at"] };

        _ = await Assert.That(entry.Authors[0]).IsEqualTo("Jane");
        _ = await Assert.That(entry.Categories[0]).IsEqualTo("cat");
    }

    [Test]
    public async Task FeedModel_TitleAndLanguage_AreCleanedOnCreationAndWith()
    {
        var created = new FeedModel(FeedFormat.Rss, "a\u0000b", Site, FeedUrl, "e\u0001n", Date, []);
        var changed = Feed() with { Title = "x\u0002y", Language = "d\u0003e" };

        _ = await Assert.That(created.Title).IsEqualTo("ab");
        _ = await Assert.That(created.Language).IsEqualTo("en");
        _ = await Assert.That(changed.Title).IsEqualTo("xy");
        _ = await Assert.That(changed.Language).IsEqualTo("de");
        _ = await Assert.That(created.Format).IsEqualTo(FeedFormat.Rss);
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("ftp://example.test/")]
    [Arguments("/relative")]
    [Arguments("mailto:a@example.test")]
    public async Task Urls_NotAbsoluteHttp_Rejected(string address)
    {
        var bad = new Uri(address, UriKind.RelativeOrAbsolute);

        _ = Assert.Throws<ArgumentException>(() => _ = new FeedEntry(bad, "T", Date, "S"));
        _ = Assert.Throws<ArgumentException>(() => _ = Entry() with { Url = bad });
        _ = Assert.Throws<ArgumentException>(() =>
            _ = new FeedModel(FeedFormat.Atom, "F", bad, FeedUrl, "en", Date, [])
        );
        _ = Assert.Throws<ArgumentException>(() => _ = new FeedModel(FeedFormat.Atom, "F", Site, bad, "en", Date, []));
        _ = Assert.Throws<ArgumentException>(() => _ = Feed() with { SiteUrl = bad });
        _ = Assert.Throws<ArgumentException>(() => _ = Feed() with { FeedUrl = bad });
        _ = Assert.Throws<ArgumentException>(() => _ = new SitemapEntry(bad));
        _ = Assert.Throws<ArgumentException>(() => _ = new SitemapEntry(Site) with { Url = bad });
        _ = await Assert.That(bad).IsNotNull();
    }

    [Test]
    public async Task SitemapEntry_Defaults_AndModel()
    {
        var entry = new SitemapEntry(new Uri("http://example.test/a"));

        _ = await Assert.That(entry.LastModified).IsNull();
        _ = await Assert.That(new SitemapModel([entry]).Entries.Count).IsEqualTo(1);
        _ = await Assert.That((entry with { LastModified = Date }).LastModified).IsEqualTo(Date);
    }

    [Test]
    public async Task HeadModel_Init_Works()
    {
        var head = new HeadModel
        {
            CanonicalUrl = Site,
            Description = "d",
            Alternates = [new AlternateLink("de", Site)],
            Feeds = [new FeedLink("F", FeedUrl, FeedFormat.Atom)],
            Breadcrumbs = [new NavigationItem("Home", Site)],
            Published = Date,
            Authors = ["Jane"],
        };

        _ = await Assert.That(head.Alternates.Count).IsEqualTo(1);
        _ = await Assert.That(head.Feeds[0].Format).IsEqualTo(FeedFormat.Atom);
    }
}
