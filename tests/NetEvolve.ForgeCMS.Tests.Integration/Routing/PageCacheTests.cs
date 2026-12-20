namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;

public class PageCacheTests
{
    private static Task<RoutingHost> StartAsync(
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        IReadOnlyList<CollectionDefinition>? collections = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            collections ?? StandardSite.Collections(),
            StandardSite.Pages(),
            options,
            services,
            cancellationToken: ct
        );

    private static ContentChanged Changed(ContentItem item) =>
        new()
        {
            ContentId = item.Id,
            Path = item.Path,
            Kind = ChangeKind.Updated,
            Version = item.Version,
        };

    private static IReadOnlyList<CollectionDefinition> Unlisted() =>
        [
            new("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout"),
            new("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout", ListingPlaces.None, 2),
        ];

    [Test]
    public async Task SecondRequest_IsServedFromTheCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        var reads = host.Parts.CountingStore.Reads;
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(host.Parts.CountingStore.Reads).IsEqualTo(reads);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(second.Header("ETag")).IsEqualTo(first.Header("ETag"));
    }

    [Test]
    public async Task Overview_IsCachedPerPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        var second = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        _ = await host.GetAsync("/posts/page/2", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
        _ = await Assert.That(second.Body).Contains("Page 2 of 3");
    }

    [Test]
    public async Task CacheKey_IgnoresQueryHostAndHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var plain = await host.GetAsync("/about", cancellationToken: ct);
        var poisoned = await host.GetAsync(
            "/about",
            "?utm=<script>alert(1)</script>&page=2",
            h =>
            {
                h.Host = "evil.example";
                h["X-Forwarded-Host"] = "evil.example";
                h["X-Original-URL"] = "/secret";
                h["Accept-Language"] = "xx";
            },
            ct
        );

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(poisoned.Body).IsEqualTo(plain.Body);
        _ = await Assert.That(poisoned.Body).DoesNotContain("evil.example").And.DoesNotContain("script");
    }

    [Test]
    public async Task Misses_AreNotCached_NotFoundDraftAndUnknownRedirectTargets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/nothing", cancellationToken: ct);
        _ = await host.GetAsync("/nothing", cancellationToken: ct);
        _ = await host.GetAsync("/secret", cancellationToken: ct);
        _ = await host.GetAsync("/secret", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
    }

    [Test]
    public async Task Redirects_AreNotCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/about/", cancellationToken: ct);
        _ = await host.GetAsync("/about/", cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task ContentChanged_MakesTheNextRequestRenderFreshContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var updated = await host.UpdateBodyAsync("pages/about.md", "Brand new text", ct);

        var stale = await host.GetAsync("/about", cancellationToken: ct);
        await host.PublishAsync(Changed(updated), ct);
        var fresh = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(stale.Body).Contains("Hello");
        _ = await Assert.That(fresh.Body).Contains("Brand new text");
        _ = await Assert.That(fresh.Header("ETag")).IsNotEqualTo(stale.Header("ETag"));
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task ContentChanged_ClearsTheOverviewAndMenusOfItsCollectionOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        // The first event after the start clears everything; it comes before any page is cached.
        await host.PublishAsync(Changed(await host.UpdateBodyAsync("posts/post-1.md", "primed", ct)), ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        _ = await host.GetAsync("/posts/post-1", cancellationToken: ct);
        var updated = await host.UpdateBodyAsync("posts/post-1.md", "changed", ct);

        await host.PublishAsync(Changed(updated), ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var afterAbout = host.Parts.Counter.Renders;
        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        var afterOverview = host.Parts.Counter.Renders;
        _ = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        _ = await Assert.That(afterAbout).IsEqualTo(3);
        _ = await Assert.That(afterOverview).IsEqualTo(4);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(5);
    }

    [Test]
    public async Task ContentChanged_ClearsEveryPageThatListsItsCollectionInAMenu(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var updated = await host.UpdateBodyAsync("posts/post-1.md", "changed", ct);

        await host.PublishAsync(Changed(updated), ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task ContentChanged_OfASectionFile_ClearsThePagesItCascadesInto(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var section = new ContentChanged
        {
            ContentId = ContentId.New(),
            Path = new ContentPath("pages/_index.md"),
            Kind = ChangeKind.Updated,
        };

        await host.PublishAsync(section, ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task ContentChanged_Deleted_StopsServingTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var item = (await host.Parts.Store.GetAsync(new ContentPath("pages/about.md"), ct))!;
        await host.Parts.Store.DeleteAsync(item.Path, item.Version!.Value, ct);

        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = item.Id,
                Path = item.Path,
                Kind = ChangeKind.Deleted,
            },
            ct
        );
        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task ContentChanged_ToDraft_StopsServingTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        var item = (await host.Parts.Store.GetAsync(new ContentPath("pages/about.md"), ct))!;
        var draft = await host.Parts.Store.SaveAsync(item with { Draft = true }, item.Version, ct);

        await host.PublishAsync(Changed(draft), ct);
        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task SiteConfigurationChanged_ClearsEverything(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);

        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
    }

    [Test]
    public async Task AssetChanged_ClearsEverything(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(collections: Unlisted(), ct: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);

        await host.PublishAsync(
            new AssetChanged
            {
                AssetId = new NetEvolve.ForgeCMS.Abstractions.Assets.AssetId(Guid.NewGuid()),
                Path = new NetEvolve.ForgeCMS.Abstractions.Assets.AssetPath("media/a.png"),
                Kind = ChangeKind.Updated,
            },
            ct
        );
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
    }

    [Test]
    public async Task PageCacheDuration_NotPositive_DisablesTheCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(o => o.PageCacheDuration = TimeSpan.Zero, ct: ct);

        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task PageCacheDuration_Elapsed_RendersAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(o => o.PageCacheDuration = TimeSpan.FromMilliseconds(200), ct: ct);

        _ = await host.GetAsync("/about", cancellationToken: ct);
        await Task.Delay(TimeSpan.FromMilliseconds(600), ct);
        _ = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task CacheBackendFailure_RendersWithoutCacheAndLogs(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            services: s => s.AddSingleton<HybridCache>(FaultyHybridCache.Create(failPages: true)),
            ct: ct
        );

        var first = await host.GetAsync("/about", cancellationToken: ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Error && e.Message.Contains("page cache failed", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(2);
    }

    [Test]
    public async Task CacheBackendFailure_DoesNotHideARenderFailure(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            services: s => s.AddSingleton<HybridCache>(FaultyHybridCache.Create(failPages: true)),
            ct: ct
        );
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("render broke");

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
    }

    [Test]
    public async Task InvalidationFailure_IsLoggedAndDoesNotFailThePublisher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            services: s => s.AddSingleton<HybridCache>(FaultyHybridCache.Create(failRemove: true)),
            ct: ct
        );

        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);

        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Message.Contains("could not be invalidated", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task ETag_Matching_Answers304WithoutBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        var first = await host.GetAsync("/about", cancellationToken: ct);
        var etag = first.Header("ETag");

        foreach (var header in new[] { etag, "W/" + etag, "\"other\", " + etag, "*" })
        {
            var response = await host.GetAsync("/about", headers: h => h.IfNoneMatch = header, cancellationToken: ct);

            _ = await Assert.That(response.Status).IsEqualTo(304);
            _ = await Assert.That(response.Body).IsEmpty();
            _ = await Assert.That(response.Header("ETag")).IsEqualTo(etag);
            _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("public, max-age=0, must-revalidate");
        }
    }

    [Test]
    [Arguments("\"nope\"")]
    [Arguments("garbage without quotes")]
    [Arguments("")]
    public async Task ETag_NotMatching_Answers200(string header, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(header);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/about", headers: h => h.IfNoneMatch = header, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsNotEmpty();
    }

    [Test]
    public async Task ETag_IsStrongAndDerivedFromTheBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        var expected =
            "\""
            + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(response.Body)).AsSpan(0, 16))
            + "\"";
        _ = await Assert.That(response.Header("ETag")).IsEqualTo(expected);
    }

    [Test]
    [Arguments(0, "public, max-age=0, must-revalidate")]
    [Arguments(300, "public, max-age=300, must-revalidate")]
    [Arguments(-5, "public, max-age=0, must-revalidate")]
    public async Task ClientCache_UsesTheConfiguredMaxAge(int seconds, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(expected);
        await using var host = await StartAsync(o => o.ClientCacheMaxAge = TimeSpan.FromSeconds(seconds), ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo(expected);
    }
}
