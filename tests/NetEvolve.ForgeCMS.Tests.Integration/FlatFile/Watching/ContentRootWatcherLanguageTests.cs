namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class ContentRootWatcherLanguageTests
{
    private static string Doc(string title) => $"---\ntitle: {title}\n---\ntext\n";

    private static async Task<string?> TitleAt(WatcherHarness h, string address) =>
        await h.Services.GetRequiredService<FlatFileContentRouteIndex>().ResolveAsync(address, default)
            is PageRoute page
            ? (string?)page.Metadata["title"]
            : null;

    [Test]
    public async Task TranslationInALanguageFolder_IsServedAfterItIsCreatedChangedAndDeleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(FlatFileContentStoreLanguageTests.Config);
        h.Fixture.Write("pages/about.md", Doc("About"));
        _ = await h.StartAsync(ct);
        _ = await Assert.That(await TitleAt(h, "/de/about")).IsNull();

        h.Write("de/pages/about.md", Doc("Ueber"));
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "de/pages/about.md"), WatcherHarness.Timeout);
        _ = await Assert.That(await TitleAt(h, "/de/about")).IsEqualTo("Ueber");
        _ = await Assert.That(await TitleAt(h, "/about")).IsEqualTo("About");

        h.Write("de/pages/about.md", Doc("Ueber uns"));
        _ = await h.Content.WaitAsync(
            e => e.Count(x => x.Path.Value == "de/pages/about.md") == 2,
            WatcherHarness.Timeout
        );
        _ = await Assert.That(await TitleAt(h, "/de/about")).IsEqualTo("Ueber uns");

        h.Delete("de/pages/about.md");
        _ = await h.Content.WaitAsync(
            e => e.Count(x => x.Path.Value == "de/pages/about.md") == 3,
            WatcherHarness.Timeout
        );
        _ = await Assert.That(await TitleAt(h, "/de/about")).IsNull();
        _ = await Assert.That(await TitleAt(h, "/about")).IsEqualTo("About");
    }

    [Test]
    public async Task TranslationWithASuffix_IsServedAfterItIsCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness(FlatFileContentStoreLanguageTests.Config).StartAsync(ct);

        h.Write("pages/about.de.md", Doc("Ueber"));
        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "pages/about.de.md"), WatcherHarness.Timeout);

        _ = await Assert.That(await TitleAt(h, "/de/about")).IsEqualTo("Ueber");
    }
}
