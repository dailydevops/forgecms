namespace NetEvolve.ForgeCMS.Tests.Unit.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.ReadingAids;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;

public class ForgeCacheInvalidatorTests
{
    // Events are dispatched in parallel: a separate handler for the snapshots could run after the page cache was dropped,
    // and a page rendered in between would be cached with the old neighbours. The invalidator drops both itself.
    [Test]
    public async Task SiteConfigurationChanged_DropsTheReadingAidSnapshots(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        var index = new InMemoryContentRouteIndex([], []);
        var snapshots = new ReadingAidsCache();
        var services = new ServiceCollection();
        _ = services.AddHybridCache();
        using var provider = services.BuildServiceProvider();
        var invalidator = new ForgeCacheInvalidator(
            provider.GetRequiredService<HybridCache>(),
            snapshots,
            provider,
            NullLogger<ForgeCacheInvalidator>.Instance
        );
        var before = await snapshots.GetAsync(store, index, null, "posts", null);
        _ = await Assert.That(await snapshots.GetAsync(store, index, null, "posts", null)).IsSameReferenceAs(before);

        await invalidator.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);

        _ = await Assert.That(await snapshots.GetAsync(store, index, null, "posts", null)).IsNotSameReferenceAs(before);
    }
}
