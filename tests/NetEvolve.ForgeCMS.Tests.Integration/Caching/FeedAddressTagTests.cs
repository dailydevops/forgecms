namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Head;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>A page that takes or releases a feed address clears every cached page, whatever its collection (WP-203k).</summary>
public class FeedAddressTagTests
{
    private const string Both =
        "Atom|https://example.test/feed.xml|Synthetic Site;Rss|https://example.test/rss.xml|Synthetic Site";
    private const string OnlyRss = "Rss|https://example.test/rss.xml|Synthetic Site";

    private static readonly IReadOnlyList<CollectionDefinition> Unlisted =
    [
        new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout"),
        new("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout", ListingPlaces.None, 2),
    ];

    private static ContentChanged Changed(string path, ChangeKind kind) =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath(path),
            Kind = kind,
        };

    private static PageRoute Taken(bool draft) =>
        new(new ContentPath("posts/feed.md"), ContentId.New(), "posts", new Dictionary<string, object?>(), draft, null);

    // The first event after the start clears everything once; every test starts after it.
    private static async Task<RoutingHost> StartPrimedAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        return host;
    }

    private static async Task<string> FeedsAsync(RoutingHost host, string path, CancellationToken ct) =>
        HeadSite.Line(await HeadSite.HeadAsync(host, path, ct: ct), "Feeds");

    [Test]
    [Arguments("/about")]
    [Arguments("/")]
    [Arguments("/posts/first")]
    [Arguments("/posts/")]
    [Arguments("/docs/guide/intro")]
    public async Task PageTakingAFeedAddress_InAnotherCollection_ClearsTheCachedPage(string page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        ct.ThrowIfCancellationRequested();
        await using var host = await StartPrimedAsync(ct);
        _ = await Assert.That(await FeedsAsync(host, page, ct)).IsEqualTo(Both);

        host.Parts.CountingIndex.Override("/feed.xml", Taken(draft: false));
        // The change happens in a collection other than the one of the page.
        var changed = page.StartsWith("/posts", StringComparison.Ordinal) ? "pages/feed.md" : "posts/feed.md";
        await host.PublishAsync(Changed(changed, ChangeKind.Created), ct);

        _ = await Assert.That(await FeedsAsync(host, page, ct)).IsEqualTo(OnlyRss);
    }

    [Test]
    public async Task PageReleasingAFeedAddress_ClearsTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        host.Parts.CountingIndex.Override("/feed.xml", Taken(draft: false));
        await host.PublishAsync(Changed("posts/feed.md", ChangeKind.Created), ct);
        _ = await Assert.That(await FeedsAsync(host, "/about", ct)).IsEqualTo(OnlyRss);

        host.Parts.CountingIndex.Override("/feed.xml", new RouteNotFound());
        await host.PublishAsync(Changed("posts/feed.md", ChangeKind.Deleted), ct);

        _ = await Assert.That(await FeedsAsync(host, "/about", ct)).IsEqualTo(Both);
    }

    [Test]
    public async Task DraftFlipOfTheFeedPage_ClearsTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartPrimedAsync(ct);
        host.Parts.CountingIndex.Override("/feed.xml", Taken(draft: true));
        await host.PublishAsync(Changed("posts/feed.md", ChangeKind.Created), ct);
        _ = await Assert.That(await FeedsAsync(host, "/about", ct)).IsEqualTo(Both);

        host.Parts.CountingIndex.Override("/feed.xml", Taken(draft: false));
        await host.PublishAsync(Changed("posts/feed.md", ChangeKind.Updated), ct);

        _ = await Assert.That(await FeedsAsync(host, "/about", ct)).IsEqualTo(OnlyRss);
    }

    [Test]
    public async Task PageTakingAFeedAddress_ClearsTheCachedPagesOfAnotherLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(
            ct,
            [
                new SeedPage("pages/plain.md", "Plain"),
                new SeedPage("posts/first.md", "First post", "x", null, StandardSite.Day),
                new SeedPage("de/posts/erster.md", "Erster Beitrag", "x", null, StandardSite.Day),
            ],
            [new SiteLanguage("en"), new SiteLanguage("de", "Deutsch")],
            collections: Unlisted
        );
        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        var before = await FeedsAsync(host, "/de/posts/erster", ct);

        host.Parts.CountingIndex.Override("/feed.xml", Taken(draft: false));
        await host.PublishAsync(Changed("pages/feed.md", ChangeKind.Created), ct);
        var after = await FeedsAsync(host, "/de/posts/erster", ct);

        _ = await Assert.That(before).Contains("feed.xml");
        _ = await Assert.That(after).DoesNotContain("feed.xml");
    }

    [Test]
    public async Task UnrelatedEdit_AfterTheFirstEvent_KeepsTheCachedPagesOfOtherCollections(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartPrimedAsync(ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        var before = host.Parts.Counter.Renders;

        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(before);
    }

    [Test]
    public async Task FirstEvent_ClearsEverything(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task ThrowingIndex_ClearsEverything_AndTheStateStaysUnknown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartPrimedAsync(ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        host.Parts.CountingIndex.ResolveFailure = new InvalidOperationException("synthetic failure");

        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        host.Parts.CountingIndex.ResolveFailure = null;
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        var afterFailure = host.Parts.Counter.Renders;

        // The state is unknown again: the next event clears everything once more, the one after it does not.
        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        var afterRecovery = host.Parts.Counter.Renders;
        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        _ = await Assert.That(afterRecovery).IsEqualTo(afterFailure + 1);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(afterRecovery);
    }
}
