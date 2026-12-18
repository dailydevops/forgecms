namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

/// <summary>A real content change in a running flat-file host: the entry appears with the page and goes with it.</summary>
public class DocumentShadowRebuildTests
{
    private static async Task<bool> EventuallyAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var until = DateTime.UtcNow + WatcherHarness.Timeout;
        while (DateTime.UtcNow < until)
        {
            ct.ThrowIfCancellationRequested();
            if (condition())
            {
                return true;
            }

            await Task.Delay(100, ct);
        }

        return condition();
    }

    [Test]
    public async Task DocumentShadowedEntry_AppearsWithThePage_AndDisappearsWhenThePageIsDeleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(configure: s =>
            DocumentHost.Register(s, new TestDocumentState(), DocumentHost.Text("/map.txt"))
        );
        _ = await h.StartAsync(ct);
        var diagnostics = h.Services.GetRequiredService<IContentDiagnostics>();
        bool Shadowed() => diagnostics.GetEntries().Any(e => e.Code == ContentDiagnosticCodes.DocumentShadowed);

        h.Write("docs/map.md", "---\ntitle: Map\npermalink: /map.txt\n---\nbody\n");
        var appeared = await EventuallyAsync(Shadowed, ct);
        h.Delete("docs/map.md");
        var gone = await EventuallyAsync(() => !Shadowed(), ct);

        _ = await Assert.That(appeared).IsTrue();
        _ = await Assert.That(gone).IsTrue();
    }
}
