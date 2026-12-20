namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Head;

/// <summary>Every cached content page carries the tag of its collection, so a change in the collection clears it (WP-203j).</summary>
public class CollectionTagTests
{
    // No collection is listed in a menu, so no menu tag hides a missing collection tag.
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

    [Test]
    [Arguments("pages/docs/index.md", ChangeKind.Created)]
    [Arguments("pages/docs/index.md", ChangeKind.Deleted)]
    [Arguments("pages/feed-page.md", ChangeKind.Created)]
    [Arguments("pages/feed-page.md", ChangeKind.Deleted)]
    public async Task ChangeInTheCollection_ClearsACachedPageOfAnUnlistedCollection(
        string changed,
        ChangeKind kind,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        _ = await host.GetAsync("/docs/guide/intro", cancellationToken: ct);

        await host.PublishAsync(Changed(changed, kind), ct);
        _ = await host.GetAsync("/docs/guide/intro", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task OneEdit_DropsTheCachedPagesOfItsCollection_AndOnlyThose(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string[] pages = ["/about", "/plain", "/summary", "/blank", "/docs/guide/intro"];
        await using var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        // The first event after the start clears everything; it comes before any page is cached.
        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        foreach (var page in pages)
        {
            _ = await host.GetAsync(page, cancellationToken: ct);
        }

        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        var before = host.Parts.Counter.Renders;

        await host.PublishAsync(Changed("pages/plain.md", ChangeKind.Updated), ct);
        foreach (var page in pages)
        {
            _ = await host.GetAsync(page, cancellationToken: ct);
        }

        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        // Churn: all N pages of the collection render again, the page of the other collection stays cached.
        _ = await Assert.That(host.Parts.Counter.Renders - before).IsEqualTo(pages.Length);
    }
}
