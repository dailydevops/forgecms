namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Head;

/// <summary>A cached post shows term counts over all collections, so a changed count clears it.</summary>
public class TermCountTagTests
{
    // No collection is listed in a menu, so no menu tag drops the post for a change elsewhere.
    private static readonly IReadOnlyList<CollectionDefinition> Unlisted =
    [
        new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout"),
        new("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout", ListingPlaces.None, 2),
    ];

    private static ContentChanged Changed(string path) =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath(path),
            Kind = ChangeKind.Updated,
        };

    [Test]
    public async Task ChangeInAnotherCollection_ThatChangesATermCount_ClearsTheCachedPost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, collections: Unlisted);
        // The first event after the start clears everything; it comes before the post is cached.
        await host.PublishAsync(Changed("pages/plain.md"), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);
        var before = host.Parts.Counter.Renders;

        // One more item with each term of the post, as if the other collection gained one.
        host.Parts.CountingIndex.ChangeTermItems = listing =>
            listing! with
            {
                Items = listing.Items with { TotalCount = listing.Items.TotalCount + 1 },
            };
        await host.PublishAsync(Changed("pages/plain.md"), ct);
        _ = await host.GetAsync("/posts/first", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(before + 1);
    }
}
