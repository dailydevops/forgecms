namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentShadowDiagnosticTests
{
    private static async Task<IReadOnlyList<ContentDiagnosticEntry>> RunAsync(RoutingHost host, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        return
        [
            .. host
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Where(e => e.Code == ContentDiagnosticCodes.DocumentShadowed),
        ];
    }

    private static Task<RoutingHost> StartAsync(IReadOnlyList<SeedPage> pages, CancellationToken ct) =>
        DocumentHost.StartAsync(pages, new TestDocumentState(), [DocumentHost.Text("/map.txt")], ct: ct);

    [Test]
    public async Task ShadowingPage_ProducesOneEntry_WithAddressAndFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/map.md", "Map", "body", StandardSite.Meta(("permalink", "/map.txt")))],
            ct
        );

        var first = await RunAsync(host, ct);
        var again = await RunAsync(host, ct);

        var entry = first.Single();
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("pages/map.md");
        _ = await Assert.That(entry.Message).Contains("/map.txt");
        _ = await Assert.That(again.Count).IsEqualTo(1);
    }

    [Test]
    public async Task EntryIsReplacedAsAWhole_SoItDisappearsWhenTheContentIsGone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var with = await StartAsync(
            [new SeedPage("pages/map.md", "Map", "body", StandardSite.Meta(("permalink", "/map.txt")))],
            ct
        );
        await using var without = await StartAsync([], ct);
        var sink = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        var registry = with.Services.GetRequiredService<DocumentRegistry>();

        await DocumentShadows.ReportAsync(registry, with.Parts.Index, sink, ct);
        await DocumentShadows.ReportAsync(registry, with.Parts.Index, sink, ct);
        var shadowed = sink.GetEntries().Count;
        await DocumentShadows.ReportAsync(registry, without.Parts.Index, sink, ct);

        _ = await Assert.That(shadowed).IsEqualTo(1);
        _ = await Assert.That(sink.GetEntries()).IsEmpty();
    }

    [Test]
    public async Task DraftAtTheAddress_AndNoContent_ProduceNoEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/d.md", "D", "x", StandardSite.Meta(("permalink", "/map.txt"), ("draft", true)))],
            ct
        );

        _ = await Assert.That(await RunAsync(host, ct)).IsEmpty();
    }
}
