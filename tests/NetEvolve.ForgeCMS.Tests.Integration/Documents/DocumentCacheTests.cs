namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentCacheTests
{
    private static ContentChanged Changed(ContentItem item) =>
        new()
        {
            ContentId = item.Id,
            Path = item.Path,
            Kind = ChangeKind.Updated,
            Version = item.Version,
        };

    [Test]
    public async Task SecondRequest_IsServedFromTheCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState();
        await using var host = await DocumentHost.StartAsync(StandardSite.Pages(), state, [DocumentHost.Xml()], ct: ct);

        var first = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        state.Text = "changed without an event";
        var second = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
    }

    [Test]
    public async Task EachDocument_HasItsOwnCacheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml(), DocumentHost.Text()],
            ct: ct
        );

        var xml = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var text = await host.GetAsync("/robots.txt", cancellationToken: ct);
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        _ = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
        _ = await Assert.That(xml.Body).IsNotEqualTo(text.Body);
    }

    [Test]
    [Arguments("pages/about.md")]
    [Arguments("posts/post-1.md")]
    [Arguments("pages/secret.md")]
    public async Task EveryContentChange_InvalidatesTheDocument(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState();
        await using var host = await DocumentHost.StartAsync(StandardSite.Pages(), state, [DocumentHost.Xml()], ct: ct);
        var before = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        state.Text = "second";
        var item = host.Parts.Items.Single(i => i.Path.Value == path);

        await host.PublishAsync(Changed(item), ct);
        var after = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(after.Body).Contains("<loc>second</loc>");
        _ = await Assert.That(after.Header("ETag")).IsNotEqualTo(before.Header("ETag"));
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task ContentChange_InvalidatesTheDocument_EvenWhenNoCollectionIsListed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState();
        IReadOnlyList<NetEvolve.ForgeCMS.Abstractions.Configuration.CollectionDefinition> unlisted =
        [
            new("pages", "pages", new("/{path}"), null, "PageLayout"),
            new(
                "posts",
                "posts",
                new("/posts/{slug}"),
                null,
                "PostLayout",
                NetEvolve.ForgeCMS.Abstractions.Configuration.ListingPlaces.None,
                2
            ),
        ];
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            state,
            [DocumentHost.Xml()],
            collections: unlisted,
            ct: ct
        );
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        state.Text = "second";

        await host.PublishAsync(Changed(host.Parts.Items.First(i => i.Path.Value == "posts/post-1.md")), ct);
        var after = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(after.Body).Contains("<loc>second</loc>");
    }

    [Test]
    public async Task SiteConfigurationChanged_InvalidatesTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState();
        await using var host = await DocumentHost.StartAsync(StandardSite.Pages(), state, [DocumentHost.Xml()], ct: ct);
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        state.Text = "second";

        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        var after = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(after.Body).Contains("<loc>second</loc>");
    }

    [Test]
    public async Task NoCache_RendersEveryTime(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml()],
            o => o.PageCacheDuration = TimeSpan.Zero,
            ct: ct
        );

        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        _ = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }
}
