namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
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

    [Test]
    public async Task Delete_HandlerDoesNotFindTheDeletedItemInTheRouteIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        h.Write("docs/gone.md", "---\ntitle: Gone\n---\nx\n");
        _ = await h.StartAsync(ct);
        var current = (await h.Store.GetAsync(new ContentPath("docs/gone.md"), ct))!;
        var index = h.Services.GetRequiredService<IContentRouteIndex>();
        var address = (await index.GetAddressAsync(current.Path, ct))!;

        await h.SendAsync(new DeleteContent(current.Path, current.Version!.Value), ct);

        var atEvent = probe().Seen.Single(s => s.Path == "docs/gone.md");
        _ = await Assert.That(atEvent.Address).IsNull();
        _ = await Assert.That(await index.ResolveAsync(address.Address, ct)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Approve_HandlerSeesThePageAsPublished(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        h.Write("docs/r.md", "---\ntitle: R\ndraft: true\nstatus: review\n---\nx\n");
        _ = await h.StartAsync(ct);
        var current = (await h.Store.GetAsync(new ContentPath("docs/r.md"), ct))!;

        _ = await h.SendAsync<ApproveContent, ContentItem>(new(current.Path, current.Version!.Value, null), ct);

        var atEvent = probe().Seen.Single(s => s.Path == "docs/r.md");
        _ = await Assert.That(atEvent.Address!.IsDraft).IsFalse();
    }

    [Test]
    public async Task TwoSavesInARow_EachEventSeesItsOwnState(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = Harness(out var probe);
        h.Write("docs/s.md", "---\ntitle: S\n---\nx\n");
        _ = await h.StartAsync(ct);
        var current = (await h.Store.GetAsync(new ContentPath("docs/s.md"), ct))!;

        var first = await h.SendAsync<SaveContent, ContentItem>(
            new(
                current with
                {
                    Metadata = new Dictionary<string, object?> { ["permalink"] = "/first" },
                },
                current.Version
            ),
            ct
        );
        _ = await h.SendAsync<SaveContent, ContentItem>(
            new(first with { Metadata = new Dictionary<string, object?> { ["permalink"] = "/second" } }, first.Version),
            ct
        );

        var seen = probe().Seen.Where(s => s.Path == "docs/s.md").Select(s => s.Address!.Address).ToList();
        _ = await Assert.That(seen).IsEquivalentTo(["/first", "/second"]);
    }

    [Test]
    public async Task RefreshFails_EventIsStillPublished_CommandSucceeds_ErrorIsLogged_OldStateKept(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        WrappedIndex? wrapped = null;
        var sink = new RecordingSink();
        await using var h = new WatcherHarness(configure: s =>
        {
            _ = s.AddSingleton<IContentDiagnosticsSink>(sink);
            _ = s.AddSingleton<IContentRouteIndex>(sp =>
                wrapped = new WrappedIndex(
                    sp.GetRequiredService<NetEvolve.ForgeCMS.FlatFile.Routing.FlatFileContentRouteIndex>()
                )
                {
                    BeforeRefresh = () => throw new InvalidOperationException("boom"),
                }
            );
        });
        _ = await h.StartAsync(ct);

        var saved = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/f.md", false), null), ct);

        _ = await Assert.That(saved.Path.Value).IsEqualTo("docs/f.md");
        _ = await Assert.That(h.Content.Events.Any(e => e.Path.Value == "docs/f.md")).IsTrue();
        _ = await Assert.That(await wrapped!.GetAddressAsync(saved.Path, ct)).IsNull();
        _ = await Assert
            .That(h.Errors.Any(e => e.Contains("Refreshing the route index", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert.That(sink.Entries.Single().Code).IsEqualTo(ContentDiagnosticCodes.RouteIndexRefreshFailed);
        _ = await Assert.That(sink.Entries.Single().SourcePath).IsEqualTo("docs/f.md");
    }

    // The first refresh of a command throws, the later ones work; the real collector holds the diagnostics.
    private static WatcherHarness FailingFirstRefresh(out Func<WrappedIndex> wrapped)
    {
        WrappedIndex? created = null;
        wrapped = () => created!;
        var calls = 0;
        return new WatcherHarness(configure: s =>
            s.AddSingleton<IContentRouteIndex>(sp =>
                created = new WrappedIndex(
                    sp.GetRequiredService<NetEvolve.ForgeCMS.FlatFile.Routing.FlatFileContentRouteIndex>()
                )
                {
                    BeforeRefresh = () =>
                    {
                        if (Interlocked.Increment(ref calls) == 1)
                        {
                            throw new InvalidOperationException("boom");
                        }
                    },
                }
            )
        );
    }

    private static List<string> RefreshFailures(WatcherHarness h) =>
        [
            .. h
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Where(e => e.Code == ContentDiagnosticCodes.RouteIndexRefreshFailed)
                .Select(e => e.SourcePath),
        ];

    [Test]
    public async Task RefreshFails_ThenACommandOnAnotherFileSucceeds_TheEntryIsGone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = FailingFirstRefresh(out _);
        _ = await h.StartAsync(ct);

        _ = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/f.md", false), null), ct);
        _ = await Assert.That(RefreshFailures(h)).IsEquivalentTo(["docs/f.md"]);

        _ = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/other.md", false), null), ct);

        _ = await Assert.That(RefreshFailures(h)).IsEmpty();
    }

    [Test]
    public async Task RefreshFails_ThenTheWatcherPassSucceeds_TheEntryIsGone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = FailingFirstRefresh(out _);
        _ = await h.StartAsync(ct);
        _ = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/f.md", false), null), ct);
        _ = await Assert.That(RefreshFailures(h)).IsEquivalentTo(["docs/f.md"]);

        h.Write("docs/zz.md", "---\ntitle: zz\n---\nx\n");
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/zz.md"), WatcherHarness.Timeout);

        _ = await Assert.That(RefreshFailures(h)).IsEmpty();
    }

    [Test]
    public async Task RefreshFails_ThenReEvaluationSucceeds_TheEntryIsGone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = FailingFirstRefresh(out _);
        _ = await h.StartAsync(ct);
        _ = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/f.md", false), null), ct);
        _ = await Assert.That(RefreshFailures(h)).IsEquivalentTo(["docs/f.md"]);

        _ = await h
            .Services.GetRequiredService<NetEvolve.ForgeCMS.FlatFile.Routing.FlatFileContentRouteIndex>()
            .ReEvaluateAsync(DateTimeOffset.UtcNow, ct);

        _ = await Assert.That(RefreshFailures(h)).IsEmpty();
    }

    [Test]
    public async Task SinkThrows_CommandStillSucceeds_AndTheEventIsPublished(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(configure: s =>
            s.AddSingleton<IContentDiagnosticsSink>(new RecordingSink { Throws = true })
        );
        _ = await h.StartAsync(ct);

        var saved = await h.SendAsync<SaveContent, ContentItem>(new(Item("docs/t.md", false), null), ct);

        _ = await Assert.That(saved.Path.Value).IsEqualTo("docs/t.md");
        _ = await Assert.That(h.Content.Events.Any(e => e.Path.Value == "docs/t.md")).IsTrue();
        _ = await Assert
            .That(h.Warnings.Any(w => w.Contains("Reporting the failed", StringComparison.Ordinal)))
            .IsTrue();
    }

    private sealed class RecordingSink : IContentDiagnosticsSink
    {
        public List<ContentDiagnosticEntry> Entries { get; } = [];

        public bool Throws { get; init; }

        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        )
        {
            if (Throws)
            {
                throw new InvalidOperationException("sink");
            }

            _ = Entries.RemoveAll(e => e.SourcePath == sourcePath);
            Entries.AddRange(entries);
        }

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) { }

        public void NotifyIndexRebuilt() { }
    }
}
