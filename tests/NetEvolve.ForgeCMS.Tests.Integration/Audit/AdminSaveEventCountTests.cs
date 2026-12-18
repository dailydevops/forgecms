namespace NetEvolve.ForgeCMS.Tests.Integration.Audit;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

/// <summary>Counts the change events one admin save produces with the real store, watcher and command pipeline.</summary>
public class AdminSaveEventCountTests
{
    [Test]
    public async Task OneAdminSave_ProducesOneEventWithSubject_AndNoneFromTheWatcher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness(realPolling: true).StartAsync(ct);
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/audit.md"),
            Title = "Audit",
            Body = "one",
        };
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        _ = await h.SendAsync<SaveContent, ContentItem>(new(item, null), ct);
        _ = await h.SendAsync<SaveAsset, AssetInfo>(
            new(new AssetPath("media/audit.png"), new MemoryStream(png), "image/png", null),
            ct
        );
        // Events are published in order: once the watcher reports the sentinel, an echo of the writes above would be in the lists.
        h.Write("docs/zz-sentinel.md", "---\ntitle: Z\n---\nx\n");
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/zz-sentinel.md"), WatcherHarness.Timeout);
        await Task.Delay(2000, ct);

        var content = h.Content.Events.Where(e => e.Path.Value == "docs/audit.md").ToList();
        var asset = h.Assets.Events.Where(e => e.Path.Value == "media/audit.png").ToList();
        _ = await Assert.That(content.Count).IsEqualTo(1);
        _ = await Assert.That(content[0].SubjectId).IsEqualTo("test-user");
        _ = await Assert.That(asset.Count).IsEqualTo(1);
        _ = await Assert.That(asset[0].SubjectId).IsEqualTo("test-user");
    }
}
