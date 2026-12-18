namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using NetEvolve.ForgeCMS.Abstractions.Messaging;

public class ContentRootWatcherAssetLanguageTests
{
    private const string Config = """
        site:
          title: Languages
          baseUrl: https://example.org
          language: en
          languages: [en, de]
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    private const string File = "de/pages/docs/guide/only-de.png";

    [Test]
    public async Task PageLocalFileInALanguageFolder_CreateUpdateDelete_EachRaiseOneEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(Config);
        h.Write("pages/docs/guide/index.md", "---\ntitle: Guide\n---\nx");
        h.Write("de/pages/docs/guide/index.md", "---\ntitle: Anleitung\n---\nx");
        _ = await h.StartAsync(ct);

        h.Write(File, "one");
        _ = await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        h.Write(File, "two");
        _ = await h.Assets.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        h.Delete(File);
        var events = await h.Assets.WaitAsync(e => e.Count == 3, WatcherHarness.Timeout);

        _ = await Assert.That(events.All(e => e.Path.Value == File)).IsTrue();
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(events[1].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(events[2].Kind).IsEqualTo(ChangeKind.Deleted);
    }
}
