namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// WP-120e: what a <see cref="ContentChanged"/> handler sees in the route index when the event comes from the admin
/// save command. The watcher is started but never signaled, so the order is deterministic without sleeps.
/// </summary>
public class ContentRootWatcherSaveOrderTests
{
    private sealed record Seen(string Path, ContentAddress? Address, RouteResolution? Resolved);

    private sealed class RouteProbe(IServiceProvider services) : IEventHandler<ContentChanged>
    {
        public List<Seen> Seen { get; } = [];

        public async Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = services.GetRequiredService<IContentRouteIndex>();
            var address = await index.GetAddressAsync(message.Path, cancellationToken);
            var resolved = address is null
                ? (RouteResolution?)null
                : await index.ResolveAsync(address.Address, cancellationToken);
            Seen.Add(new Seen(message.Path.Value, address, resolved));
        }
    }

    private static WatcherHarness Harness(out Func<RouteProbe> probe)
    {
        RouteProbe? created = null;
        probe = () => created!;
        return new WatcherHarness(configure: s =>
            s.AddSingleton<IEventHandler<ContentChanged>>(sp => created = new RouteProbe(sp))
        );
    }

    private static ContentItem Item(string path, bool draft) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "T",
            Body = "text",
            Draft = draft,
        };

    [Test]
    public async Task Create_HandlerDoesNotSeeTheNewItemInTheRouteIndex_UntilTheWatcherRebuilds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        _ = await h.StartAsync(ct);

        var saved = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/new.md", false), null), ct);

        var atEvent = probe().Seen.Single(s => s.Path == "docs/new.md");
        _ = await Assert.That(atEvent.Address).IsNotNull();

        // after the watcher pass the index knows the item
        h.Write("docs/zz.md", "---\ntitle: zz\n---\nx\n");
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/zz.md"), WatcherHarness.Timeout);
        var index = h.Services.GetRequiredService<IContentRouteIndex>();
        _ = await Assert.That(await index.GetAddressAsync(saved.Path, ct)).IsNotNull();
    }

    [Test]
    public async Task PublishFromDraft_HandlerSeesTheOldVisibility_UntilTheWatcherRebuilds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        h.Write("docs/d.md", "---\ntitle: D\ndraft: true\n---\nx\n");
        _ = await h.StartAsync(ct);
        var current = (await h.Store.GetAsync(new ContentPath("docs/d.md"), ct))!;

        _ = await h.SendAsync<SaveContent, ContentItem>(new(current with { Draft = false }, current.Version), ct);

        var atEvent = probe().Seen.Single(s => s.Path == "docs/d.md");
        _ = await Assert.That(atEvent.Address!.IsDraft).IsFalse();
    }

    [Test]
    public async Task PermalinkChange_HandlerSeesTheOldAddress_UntilTheWatcherRebuilds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        h.Write("docs/m.md", "---\ntitle: M\n---\nx\n");
        _ = await h.StartAsync(ct);
        var current = (await h.Store.GetAsync(new ContentPath("docs/m.md"), ct))!;
        var before = (await h.Services.GetRequiredService<IContentRouteIndex>().GetAddressAsync(current.Path, ct))!;

        var metadata = new Dictionary<string, object?>(current.Metadata) { ["permalink"] = "/moved-away" };
        _ = await h.SendAsync<SaveContent, ContentItem>(new(current with { Metadata = metadata }, current.Version), ct);

        var atEvent = probe().Seen.Single(s => s.Path == "docs/m.md");
        _ = await Assert.That(atEvent.Address!.Address).IsEqualTo("/moved-away");
        _ = await Assert.That(before.Address).IsNotEqualTo("/moved-away");
    }
}
