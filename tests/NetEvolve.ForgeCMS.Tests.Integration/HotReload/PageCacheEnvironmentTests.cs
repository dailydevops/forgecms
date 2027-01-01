namespace NetEvolve.ForgeCMS.Tests.Integration.HotReload;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

public class PageCacheEnvironmentTests
{
    [Test]
    public async Task KeyOf_DiffersPerEnvironment(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var route = new PageRoute(
            new ContentPath("pages/a.md"),
            ContentId.New(),
            "pages",
            new Dictionary<string, object?>(),
            false,
            null
        );
        var target = new ContentTarget(route, false);

        var development = PageCacheKeys.KeyOf(target, "Development");
        var production = PageCacheKeys.KeyOf(target, "Production");

        _ = await Assert.That(development).IsNotNull();
        _ = await Assert.That(development).IsNotEqualTo(production);
        _ = await Assert.That(development).IsNotEqualTo(PageCacheKeys.KeyOf(target));
        _ = await Assert.That(PageCacheKeys.KeyOf(target, "Development")).IsEqualTo(development);
    }

    [Test]
    public async Task PageCache_StoresUnderTheKeyOfItsHostEnvironment(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HotReloadHost.StartAsync("Development", cancellationToken: ct);
        var route = new PageRoute(
            new ContentPath("pages/a.md"),
            ContentId.New(),
            "pages",
            new Dictionary<string, object?>(),
            false,
            null
        );
        var target = new ContentTarget(route, false);
        var site = host.Services.GetRequiredService<ISiteConfigurationProvider>().Current;
        var body = new byte[] { 1, 2, 3 };

        _ = await host
            .Services.GetRequiredService<PageCache>()
            .GetOrRenderAsync(target, site, _ => ValueTask.FromResult(body), ct);

        var cache = host.Services.GetRequiredService<HybridCache>();
        var inDevelopment = await cache.GetOrCreateAsync(
            PageCacheKeys.KeyOf(target, "Development")!,
            _ => ValueTask.FromResult(new CachedPage([])),
            cancellationToken: ct
        );
        var inProduction = await cache.GetOrCreateAsync(
            PageCacheKeys.KeyOf(target, "Production")!,
            _ => ValueTask.FromResult(new CachedPage([])),
            cancellationToken: ct
        );

        _ = await Assert.That(inDevelopment.Bytes.ToArray()).IsEquivalentTo(body);
        _ = await Assert.That(inProduction.Bytes.ToArray()).IsEmpty();
    }
}
