namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using System.ServiceModel.Syndication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class FeedTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static SeedPage Post(string name, string title, int day, params (string Key, object? Value)[] meta) =>
        new($"posts/{name}.md", title, "body", Meta(meta), StandardSite.Day.AddDays(day));

    private static string Titles(SyndicationFeed feed) => string.Join('|', feed.Items.Select(i => i.Title.Text));

    [Test]
    [Arguments("/feed.xml", "application/atom+xml; charset=utf-8")]
    [Arguments("/rss.xml", "application/rss+xml; charset=utf-8")]
    public async Task Feed_ParsesAsAFeed_WithTheNewestEntriesFirst(
        string path,
        string contentType,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);
        var feed = FeedsHost.ReadFeed(response.Body);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo(contentType);
        _ = await Assert.That(feed.Title.Text).IsEqualTo("Synthetic Site");
        _ = await Assert.That(feed.Language).IsEqualTo("en-US");
        _ = await Assert.That(Titles(feed)).IsEqualTo("Post 5|Post 4|Post 3|Post 2|Post 1");
        var first = feed.Items.First();
        _ = await Assert.That(first.Id).IsEqualTo($"{FeedsHost.Base}/posts/post-5");
        _ = await Assert.That(first.Links.Any(l => l.Uri.AbsoluteUri == $"{FeedsHost.Base}/posts/post-5")).IsTrue();
        _ = await Assert.That(first.Summary.Text).IsEqualTo("Summary 5");
        _ = await Assert.That(first.PublishDate).IsEqualTo(StandardSite.Day.AddDays(5));
        _ = await Assert.That(feed.LastUpdatedTime).IsEqualTo(StandardSite.Day.AddDays(5));
        _ = await Assert.That(first.Authors).IsEmpty();
        _ = await Assert.That(first.Contributors).IsEmpty();
    }

    [Test]
    public async Task AtomFeed_HasTheSiteTitleAsAuthor_AndItsOwnAddressAsId(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);

        var feed = FeedsHost.ReadFeed((await host.GetAsync("/feed.xml", cancellationToken: ct)).Body);

        _ = await Assert.That(feed.Id).IsEqualTo($"{FeedsHost.Base}/feed.xml");
        _ = await Assert.That(feed.Authors.Single().Name).IsEqualTo("Synthetic Site");
        _ = await Assert.That(feed.Authors.Single().Email).IsNullOrEmpty();
        _ = await Assert
            .That(
                feed.Links.Any(l => l.RelationshipType == "self" && l.Uri.AbsoluteUri == $"{FeedsHost.Base}/feed.xml")
            )
            .IsTrue();
    }

    [Test]
    [Arguments("/feed.xml")]
    [Arguments("/rss.xml")]
    public async Task Feed_NeverListsDraftsHiddenItemsAliasesOrUndatedItems(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages =
        [
            Post("visible", "Visible", 1, ("aliases", new List<object?> { "/old-visible" })),
            Post("draft", "Draft", 2, ("draft", true)),
            new SeedPage("posts/undated.md", "Undated", "x"),
            new SeedPage("pages/dated-page.md", "Dated page", "x", null, StandardSite.Day),
            new SeedPage("pages/undated-page.md", "Undated page", "x"),
            Post("wip/hidden", "Hidden by cascade", 3),
            new SeedPage(
                "posts/wip/_index.md",
                "WIP",
                "x",
                Meta(("cascade", new Dictionary<string, object?> { ["draft"] = true }))
            ),
            Post("a/dup", "Duplicate A", 4, ("permalink", "/posts/dup")),
            Post("b/dup", "Duplicate B", 5, ("permalink", "/posts/dup")),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);
        var feed = FeedsHost.ReadFeed(response.Body);

        _ = await Assert.That(Titles(feed)).IsEqualTo("Visible|Dated page");
        _ = await Assert.That(response.Body).DoesNotContain("old-visible").And.DoesNotContain("/page/2");
    }

    [Test]
    public async Task Feed_EntriesFollowPublishedDescending_ThenTheAddressOrdinal(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages =
        [
            Post("b", "B", 1),
            Post("a", "A", 1),
            Post("c", "C", 2),
            new SeedPage("pages/zzz.md", "Z page", "x", null, StandardSite.Day.AddDays(1)),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var first = (await host.GetAsync("/feed.xml", cancellationToken: ct)).Body;
        var second = (await host.GetAsync("/feed.xml", cancellationToken: ct)).Body;
        var titles = Titles(FeedsHost.ReadFeed(first));

        // /posts/a, /posts/b, /zzz compare ordinally.
        _ = await Assert.That(titles).IsEqualTo("C|A|B|Z page");
        _ = await Assert.That(second).IsEqualTo(first);
    }

    [Test]
    public async Task Feed_EntryCountOption_LimitsTheEntries_AcrossCollections(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages(4))
        {
            new("pages/dated.md", "Dated page", "x", null, StandardSite.Day.AddDays(9)),
        };
        await using var host = await FeedsHost.StartAsync(pages, o => o.FeedEntryCount = 3, ct: ct);

        var feed = FeedsHost.ReadFeed((await host.GetAsync("/feed.xml", cancellationToken: ct)).Body);

        _ = await Assert.That(Titles(feed)).IsEqualTo("Dated page|Post 4|Post 3");
    }

    [Test]
    public async Task Feed_DefaultEntryCount_IsTwenty(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = Enumerable.Range(1, 25).Select(n => Post($"p{n:00}", $"P{n}", n)).ToArray();
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var feed = FeedsHost.ReadFeed((await host.GetAsync("/rss.xml", cancellationToken: ct)).Body);

        _ = await Assert.That(feed.Items.Count()).IsEqualTo(20);
        _ = await Assert.That(feed.Items.First().Title.Text).IsEqualTo("P25");
        _ = await Assert.That(feed.Items.Last().Title.Text).IsEqualTo("P6");
    }

    [Test]
    [Arguments(0)]
    [Arguments(101)]
    [Arguments(-5)]
    public async Task FeedEntryCount_OutOfRange_StopsTheStart(int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(async () => await FeedsHost.StartAsync(options: o => o.FeedEntryCount = count, ct: ct))
            .Throws<OptionsValidationException>();
    }

    [Test]
    [Arguments(1)]
    [Arguments(100)]
    public async Task FeedEntryCount_AtTheBounds_Starts(int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(options: o => o.FeedEntryCount = count, ct: ct);

        _ = await Assert.That((await host.GetAsync("/feed.xml", cancellationToken: ct)).Status).IsEqualTo(200);
    }

    [Test]
    [Arguments("/feed.xml")]
    [Arguments("/rss.xml")]
    public async Task Feed_OfAnEmptySite_IsValid_AndUsesTheEpoch(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync([], ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);
        var feed = FeedsHost.ReadFeed(response.Body);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(feed.Items).IsEmpty();
        _ = await Assert.That(feed.LastUpdatedTime).IsEqualTo(DateTimeOffset.UnixEpoch);
    }

    [Test]
    [Arguments("/feed.xml")]
    [Arguments("/rss.xml")]
    public async Task Feed_HostileText_StaysLiteralText_AndTheDocumentStaysWellFormed(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string Hostile = "]]> & <script>alert(1)</script> \"q\" 'a' \u0001\u0008 \uD800 end";
        const string Cleaned = "]]> & <script>alert(1)</script> \"q\" 'a'   end";
        SeedPage[] pages =
        [
            new SeedPage(
                "posts/hostile.md",
                Hostile,
                "x",
                Meta(("summary", Hostile + " <b>bold</b>"), ("tags", new List<object?> { Hostile })),
                StandardSite.Day
            ),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);
        var feed = FeedsHost.ReadFeed(response.Body);
        var entry = feed.Items.Single();

        _ = await Assert.That(entry.Title.Text).IsEqualTo(Cleaned);
        _ = await Assert.That(entry.Summary.Text).IsEqualTo(Cleaned + " <b>bold</b>");
        _ = await Assert.That(response.Body).DoesNotContain("<script>").And.DoesNotContain("<b>bold");
        _ = await Assert.That(response.Body).Contains("&lt;script&gt;");
    }

    [Test]
    public async Task Summary_IsPlainTextOnly_CutAtTextElementBoundary_AndMissingMeansNone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // 499 letters, then "e" with a combining accent: the pair is one text element and would reach 501 characters.
        var longText = new string('a', 499) + "e\u0301" + "tail";
        SeedPage[] pages =
        [
            Post("long", "Long", 5, ("summary", longText)),
            Post("exact", "Exact", 4, ("summary", new string('b', 500))),
            Post("none", "None", 3),
            Post("blank", "Blank", 2, ("summary", "   ")),
            Post("number", "Number", 1, ("summary", 42)),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        foreach (var path in new[] { "/feed.xml", "/rss.xml" })
        {
            var feed = FeedsHost.ReadFeed((await host.GetAsync(path, cancellationToken: ct)).Body);
            var byTitle = feed.Items.ToDictionary(i => i.Title.Text);

            _ = await Assert.That(byTitle["Long"].Summary.Text).IsEqualTo(new string('a', 499));
            _ = await Assert.That(byTitle["Exact"].Summary.Text.Length).IsEqualTo(500);
            _ = await Assert.That(byTitle["None"].Summary).IsNull();
            _ = await Assert.That(byTitle["Blank"].Summary).IsNull();
            _ = await Assert.That(byTitle["Number"].Summary).IsNull();
        }
    }

    [Test]
    public async Task Feed_NeverContainsTheOwnerOfAnItem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);
        var current = (await host.Parts.Store.GetAsync(new ContentPath("posts/post-1.md"), ct))!;
        _ = await host.Parts.Store.SaveAsync(current with { OwnerId = "synthetic-owner-1" }, current.Version, ct);

        var atom = (await host.GetAsync("/feed.xml", cancellationToken: ct)).Body;
        var rss = (await host.GetAsync("/rss.xml", cancellationToken: ct)).Body;
        var map = (await host.GetAsync("/sitemap.xml", cancellationToken: ct)).Body;

        _ = await Assert.That(atom).DoesNotContain("synthetic-owner-1");
        _ = await Assert.That(rss).DoesNotContain("synthetic-owner-1");
        _ = await Assert.That(map).DoesNotContain("synthetic-owner-1");
    }

    [Test]
    [Arguments("/feed.xml")]
    [Arguments("/rss.xml")]
    [Arguments("/sitemap.xml")]
    public async Task Addresses_NeverDependOnTheRequestHost(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);

        var response = await host.GetAsync(
            path,
            headers: h =>
            {
                h["Host"] = "evil.example";
                h["X-Forwarded-Host"] = "evil.example";
            },
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("evil.example").And.Contains(FeedsHost.Base);
    }

    [Test]
    public async Task ContentChange_GivesNewFeedContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);
        var before = await host.GetAsync("/feed.xml", cancellationToken: ct);
        var item = (await host.Parts.Store.GetAsync(new ContentPath("posts/post-5.md"), ct))!;
        var saved = await host.Parts.Store.SaveAsync(item with { Title = "Renamed post" }, item.Version, ct);

        var stale = await host.GetAsync("/feed.xml", cancellationToken: ct);
        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = saved.Id,
                Path = saved.Path,
                Kind = ChangeKind.Updated,
                Version = saved.Version,
            },
            ct
        );
        var after = await host.GetAsync("/feed.xml", cancellationToken: ct);

        _ = await Assert.That(before.Body).Contains("Post 5");
        _ = await Assert.That(stale.Body).IsEqualTo(before.Body);
        _ = await Assert.That(after.Body).Contains("Renamed post").And.DoesNotContain(">Post 5<");
    }

    [Test]
    public async Task ReplacedTemplate_ChangesTheOutput(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(
            services: FeedsHost.Replace<NetEvolve.ForgeCMS.Abstractions.Templates.FeedTemplate, ReplacedFeed>(),
            ct: ct
        );

        var atom = await host.GetAsync("/feed.xml", cancellationToken: ct);
        var rss = await host.GetAsync("/rss.xml", cancellationToken: ct);

        _ = await Assert.That(atom.Body).IsEqualTo("<replaced-feed Atom=\"5\"></replaced-feed>");
        _ = await Assert.That(rss.Body).IsEqualTo("<replaced-feed Rss=\"5\"></replaced-feed>");
    }

    [Test]
    public async Task RealContentAtTheAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages = [new("pages/feed.md", "Feed page", "page body", Meta(("permalink", "/feed.xml")))];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/feed.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("page body");
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
    }
}
