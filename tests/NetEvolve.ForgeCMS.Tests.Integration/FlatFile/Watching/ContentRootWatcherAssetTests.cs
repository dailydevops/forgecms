namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Messaging;

public class ContentRootWatcherAssetTests
{
    private static async Task<IReadOnlyList<AssetChanged>> SentinelAsync(WatcherHarness h, string name)
    {
        h.Write($"media/{name}.png", name);
        return await h.Assets.WaitAsync(e => e.Any(x => x.Path.Value == $"media/{name}.png"), WatcherHarness.Timeout);
    }

    [Test]
    public async Task MediaFile_CreateUpdateDelete_EachRaiseOneEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("media/a.png", "one");
        var created = (await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout))[0];
        h.Write("media/a.png", "two");
        _ = await h.Assets.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        h.Delete("media/a.png");
        _ = await h.Assets.WaitAsync(e => e.Count == 3, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz1");

        var events = h.Assets.Events;
        _ = await Assert.That(events.Count).IsEqualTo(4);
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(events[1].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(events[1].Version).IsNotEqualTo(created.Version);
        _ = await Assert.That(events[2].Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(events[2].Version).IsNull();
        _ = await Assert.That(events[2].AssetId).IsEqualTo(created.AssetId);
    }

    [Test]
    public async Task MediaFile_Rename_RaisesDeletedAndCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("media/old.png", "x");
        _ = await h.StartAsync(ct);

        h.Move("media/old.png", "media/new.png");
        var events = await h.Assets.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz2");

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(3);
        _ = await Assert.That(events.Single(e => e.Kind == ChangeKind.Deleted).Path.Value).IsEqualTo("media/old.png");
        _ = await Assert.That(events.Single(e => e.Kind == ChangeKind.Created).Path.Value).IsEqualTo("media/new.png");
    }

    [Test]
    public async Task Companion_Change_RaisesUpdatedForItsAsset(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("media/a.png", "x");
        h.Write("media/a.png.meta.json", """{"contentType":"image/png"}""");
        _ = await h.StartAsync(ct);

        h.Write("media/a.png.meta.json", """{"contentType":"image/webp"}""");
        var events = await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz3");

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(2);
        _ = await Assert.That(events[0].Path.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Updated);
    }

    [Test]
    public async Task Companion_AndAssetChangedTogether_RaiseOneEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("media/a.png", "x");
        h.Write("media/a.png.meta.json", """{"contentType":"image/png"}""");
        _ = await h.StartAsync(ct);

        h.Write("media/a.png", "changed");
        h.Write("media/a.png.meta.json", """{"contentType":"image/webp"}""");
        _ = await h.Assets.WaitAsync(e => e.Count >= 1, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz4");

        _ = await Assert.That(h.Assets.Events.Count(e => e.Path.Value == "media/a.png")).IsEqualTo(1);
    }

    [Test]
    public async Task CompanionOfAMissingAsset_RaisesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("media/ghost.png.meta.json", """{"contentType":"image/png"}""");
        _ = await SentinelAsync(h, "zz5");

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task PageLocalAsset_IsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/guide/index.md", "---\ntitle: G\n---\nx\n");
        _ = await h.StartAsync(ct);

        h.Write("docs/guide/pic.png", "x");
        var events = await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/guide/pic.png");
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
    }

    [Test]
    public async Task StoreWriteAndDelete_AreReportedOnce_ALaterExternalEditOnceMore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        var path = new AssetPath("media/s.png");

        var saved = await h.SendAsync<SaveAsset, AssetInfo>(
            new(path, new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), "image/png", null),
            ct
        );
        _ = await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz6");
        _ = await Assert.That(h.Assets.Events.Count(e => e.Path == path)).IsEqualTo(1);

        h.Write("media/s.png", "external");
        _ = await h.Assets.WaitAsync(e => e.Count(x => x.Path == path) == 2, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz6b");
        var forS = h.Assets.Events.Where(e => e.Path == path).ToList();
        _ = await Assert.That(forS.Count).IsEqualTo(2);
        _ = await Assert.That(forS[1].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(forS[1].Version).IsNotEqualTo(saved.Version);

        var store = h.Services.GetRequiredService<IAssetStore>();
        var current = (await store.GetAsync(path, default))!.Info;
        await h.SendAsync(new DeleteAsset(path, current.Version), ct);
        _ = await h.Assets.WaitAsync(e => e.Count(x => x.Path == path) == 3, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz6c");
        _ = await Assert.That(h.Assets.Events.Count(e => e.Path == path)).IsEqualTo(3);
    }

    [Test]
    public async Task IgnoredNames_RaiseNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("media/.hidden.png", "x");
        h.Write("media/pic.png~", "x");
        h.Write("media/.pic.png.swp", "x");
        h.Write("media/pic.png.swp", "x");
        h.Write("media/pic.png.swx", "x");
        h.Write("docs/.a.md.0123.tmp", "x");
        h.Write("docs/a.md~", "x");
        _ = await SentinelAsync(h, "zz7");

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(1);
        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Symlinks_AreNeverFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        using var outside = new Content.FlatFileFixture();
        outside.Write("secret.png", "secret");
        outside.Write("dir/inner.png", "secret");
        if (
            !Content.FlatFileFixture.TryLink(
                Path.Combine(h.Fixture.Root, "media-link.png"),
                Path.Combine(outside.Root, "secret.png"),
                directory: false
            )
        )
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        _ = Directory.CreateDirectory(Path.Combine(h.Fixture.Root, "media"));
        _ = Content.FlatFileFixture.TryLink(
            Path.Combine(h.Fixture.Root, "media/file.png"),
            Path.Combine(outside.Root, "secret.png"),
            directory: false
        );
        _ = Content.FlatFileFixture.TryLink(
            Path.Combine(h.Fixture.Root, "media/dir"),
            Path.Combine(outside.Root, "dir"),
            directory: true
        );
        h.Trigger();
        _ = await SentinelAsync(h, "zz8");
        outside.Write("secret.png", "changed");
        outside.Write("dir/inner.png", "changed");
        h.Trigger();
        _ = await SentinelAsync(h, "zz8b");

        _ = await Assert
            .That(h.Assets.Events.Select(e => e.Path.Value).Order().ToArray())
            .IsEquivalentTo(["media/zz8.png", "media/zz8b.png"]);
    }

    [Test]
    public async Task UnreadableMediaFolder_PublishesNoAssetEvent_NotWhileUnreadableNorWhenReadableAgain(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("media/a.png", "x");
        _ = await h.StartAsync(ct);

        using (Permissions.Deny(Path.Combine(h.Fixture.Root, "media")))
        {
            h.Trigger();
            await h.WaitForLogAsync(
                Microsoft.Extensions.Logging.LogLevel.Warning,
                "failed. Keeping the last state and trying again"
            );
        }

        h.Trigger();
        h.Write("docs/after.md", "---\ntitle: T\n---\nx\n");
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/after.md"), WatcherHarness.Timeout);

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(0);
    }
}
