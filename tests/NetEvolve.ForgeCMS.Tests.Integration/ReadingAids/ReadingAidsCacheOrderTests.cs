namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.Pulse.Extensibility;
using static ReadingAidsHost;

/// <summary>
/// Pulse runs the handlers of one event in parallel, so any order of the page-cache invalidator and the reading-aid
/// handler is possible. A page rendered between the two must not stay in the page cache with the old neighbours.
/// </summary>
public class ReadingAidsCacheOrderTests
{
    private static async Task<string> RenamedNeighbourIsShownAsync(string first, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/posts/alpha", cancellationToken: ct);
        var beta = (await host.Parts.Store.GetAsync(new ContentPath("posts/beta.md"), ct))!;
        var saved = await host.Parts.Store.SaveAsync(beta with { Title = "Beta renamed" }, beta.Version, ct);
        var changed = new ContentChanged
        {
            ContentId = saved.Id,
            Path = saved.Path,
            Kind = ChangeKind.Updated,
            Version = saved.Version,
        };

        using var scope = host.Services.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IEventHandler<ContentChanged>>().ToList();
        var invalidator = handlers.Single(h => h.GetType().Name == "ForgeCacheInvalidator");
        var aids = handlers.Single(h => h.GetType().Name == "ReadingAidsHandler");
        var (one, other) = first == "tags" ? (invalidator, aids) : (aids, invalidator);

        await one.HandleAsync(changed, ct);
        // A visitor asks for the post between the two drops.
        _ = await host.GetAsync("/posts/alpha", cancellationToken: ct);
        await other.HandleAsync(changed, ct);

        return (await host.GetAsync("/posts/alpha", cancellationToken: ct)).Body;
    }

    [Test]
    public async Task SnapshotsDroppedFirst_ThePageShowsTheChange(CancellationToken ct) =>
        _ = await Assert.That(await RenamedNeighbourIsShownAsync("snapshots", ct)).Contains("Beta renamed");

    [Test]
    public async Task PageCacheTagsDroppedFirst_ThePageShowsTheChange(CancellationToken ct) =>
        _ = await Assert.That(await RenamedNeighbourIsShownAsync("tags", ct)).Contains("Beta renamed");

    [Test]
    public async Task SiteConfigurationChanged_ClearsTheSnapshotsAndThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/posts/alpha", cancellationToken: ct);
        var beta = (await host.Parts.Store.GetAsync(new ContentPath("posts/beta.md"), ct))!;
        _ = await host.Parts.Store.SaveAsync(beta with { Title = "Beta renamed" }, beta.Version, ct);

        await host.PublishAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);

        _ = await Assert
            .That((await host.GetAsync("/posts/alpha", cancellationToken: ct)).Body)
            .Contains("Beta renamed");
    }

    [Test]
    public async Task SiteConfigurationChanged_CancelledToken_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        using var scope = host.Services.CreateScope();
        var invalidator = scope
            .ServiceProvider.GetServices<IEventHandler<SiteConfigurationChanged>>()
            .Single(h => h.GetType().Name == "ForgeCacheInvalidator");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        _ = await Assert
            .That(async () =>
                await invalidator.HandleAsync(
                    new SiteConfigurationChanged { Kind = ChangeKind.Updated },
                    cancelled.Token
                )
            )
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task WithoutTheReadingAidsCache_TheInvalidatorStillRemovesTheTags(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);
        var rendered = host.Parts.Counter.Renders;
        await using var empty = new ServiceCollection().BuildServiceProvider();
        var invalidator = new ForgeCacheInvalidator(
            host.Services.GetRequiredService<HybridCache>(),
            empty,
            NullLogger<ForgeCacheInvalidator>.Instance
        );

        await invalidator.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        _ = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsGreaterThan(rendered);
    }
}
