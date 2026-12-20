namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The head is the same in a served page, a cached page and an exported page, and a changed overview or profile clears the cached page (WP-130g).</summary>
public class HeadConsistencyTests
{
    private static ContentChanged Changed(string path) =>
        new()
        {
            ContentId = ContentId.New(),
            Path = new ContentPath(path),
            Kind = ChangeKind.Updated,
        };

    [Test]
    [Arguments("/about", "about/index.html")]
    [Arguments("/posts/first", "posts/first/index.html")]
    [Arguments("/posts/", "posts/index.html")]
    [Arguments("/tags/news/", "tags/news/index.html")]
    [Arguments("/authors/jane/", "authors/jane/index.html")]
    [Arguments("/docs/guide/intro", "docs/guide/intro/index.html")]
    public async Task ExportedPage_HasTheHeadOfTheServedPage(string path, string file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var served = await HeadSite.StartAsync(ct);
        await using var export = await ExportHost.StartAsync(
            StandardSite.Collections(),
            HeadSite.Pages(),
            configureServices: (s, _) =>
                s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<SiteLayout, HeadDumpSiteLayout>())
                ),
            cancellationToken: ct
        );
        _ = await export.ExportAsync(cancellationToken: ct);

        var live = await HeadSite.HeadAsync(served, path, ct: ct);
        var stored = HeadSite.Dump(await File.ReadAllTextAsync(Path.Combine(export.Output, file), ct));

        _ = await Assert.That(stored).IsEqualTo(live);
        _ = await Assert.That(HeadSite.Line(stored, "Url")).StartsWith("https://example.test/");
    }

    [Test]
    public async Task CachedPage_HasTheHeadOfTheFirstRender(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var first = await HeadSite.HeadAsync(host, "/posts/first", ct: ct);
        var second = await HeadSite.HeadAsync(host, "/posts/first", ct: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(second).IsEqualTo(first);
    }

    [Test]
    [Arguments("pages/docs/_index.md", "/docs/guide/intro")]
    [Arguments("authors/jane.md", "/posts/first")]
    [Arguments("authors/jane.md", "/authors/jane/")]
    [Arguments("posts/_index.md", "/posts/")]
    [Arguments("posts/_index.md", "/posts/first")]
    public async Task ChangedOverviewOrProfile_ClearsThePagesThatShowIt(
        string changed,
        string page,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        // No collection is listed in a menu, so no menu tag hides a missing tag of the head data.
        IReadOnlyList<CollectionDefinition> collections =
        [
            new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout"),
            new("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout", ListingPlaces.None, 2),
        ];
        await using var host = await HeadSite.StartAsync(ct, collections: collections);
        _ = await host.GetAsync(page, cancellationToken: ct);

        await host.PublishAsync(Changed(changed), ct);
        _ = await host.GetAsync(page, cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }
}
