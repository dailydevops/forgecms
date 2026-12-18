namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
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
        _ = await Assert
            .That(entry.Arguments)
            .IsEqualTo(
                ContentDiagnosticArguments.Of(("kind", "file"), ("address", "/map.txt"), ("file", "pages/map.md"))
            );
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

    [Test]
    public async Task WithoutARegistry_TheEntriesOfTheOwnerStayAsTheyAre(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([], ct);
        var sink = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        sink.ReplaceAll(
            DocumentShadows.Owner,
            [
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.DocumentShadowed,
                    "pages/kept.md",
                    null,
                    null,
                    "kept"
                ),
            ]
        );

        await DocumentShadows.ReportAsync(null, host.Parts.Index, sink, ct);

        _ = await Assert.That(sink.GetEntries().Single().Message).IsEqualTo("kept");
    }

    [Test]
    public async Task AliasAtTheAddress_IsNamed_AndTheAddressIsTheSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/about.md",
                    "About",
                    "text",
                    StandardSite.Meta(("aliases", new List<object?> { "/map.txt" }))
                ),
            ],
            ct
        );

        var entry = (await RunAsync(host, ct)).Single();

        _ = await Assert.That(entry.SourcePath).IsEqualTo("/map.txt");
        _ = await Assert.That(entry.Message).Contains("an alias of /about");
        _ = await Assert
            .That(entry.Arguments)
            .IsEqualTo(ContentDiagnosticArguments.Of(("kind", "alias"), ("address", "/map.txt"), ("target", "/about")));
    }

    [Test]
    public async Task PageLocalFileAtTheAddress_IsTheSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await DocumentHost.StartAsync(
            [new SeedPage("pages/docs/index.md", "Docs", "body"), new SeedPage("pages/docs/robots.txt", "file")],
            new TestDocumentState(),
            [DocumentHost.Text("/docs/robots.txt")],
            ct: ct
        );

        var entry = (await RunAsync(host, ct)).Single();

        _ = await Assert.That(entry.SourcePath).IsEqualTo("pages/docs/robots.txt");
        _ = await Assert.That(entry.Message).Contains("/docs/robots.txt");
    }

    [Test]
    public async Task OverviewAtTheAddress_IsNamed_AndTheAddressIsTheSource(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([], ct);
        var index = new WrappedIndex(host.Parts.Index)
        {
            OverrideResolve = a =>
                a == "/map.txt"
                    ? new SectionOverviewRoute(
                        "posts",
                        new NetEvolve.ForgeCMS.Abstractions.Content.ContentPath("pages/posts"),
                        "Posts",
                        null
                    )
                    : null,
        };
        var sink = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);

        await DocumentShadows.ReportAsync(host.Services.GetRequiredService<DocumentRegistry>(), index, sink, ct);

        var entry = sink.GetEntries().Single();
        _ = await Assert.That(entry.SourcePath).IsEqualTo("/map.txt");
        _ = await Assert.That(entry.Message).Contains("the overview of the collection posts");
        _ = await Assert
            .That(entry.Arguments)
            .IsEqualTo(ContentDiagnosticArguments.Of(("kind", "overview"), ("address", "/map.txt"), ("name", "posts")));
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TermHolder_HasKindTerm_AndTheAddressAsSource(bool page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([], ct);
        RouteResolution held = page
            ? new TermRoute(NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag, "dotnet", "DotNet")
            : new TermOverviewRoute(NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag);
        var index = new WrappedIndex(host.Parts.Index) { OverrideResolve = a => a == "/map.txt" ? held : null };
        var sink = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);

        await DocumentShadows.ReportAsync(host.Services.GetRequiredService<DocumentRegistry>(), index, sink, ct);

        var entry = sink.GetEntries().Single();
        _ = await Assert.That(entry.SourcePath).IsEqualTo("/map.txt");
        _ = await Assert
            .That(entry.Arguments)
            .IsEqualTo(ContentDiagnosticArguments.Of(("kind", "term"), ("address", "/map.txt")));
    }

    [Test]
    public async Task MoreShadowedDocumentsThanTheCap_KeepTheCap_AndCountTheRest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([], ct);
        var options = new DocumentOptions();
        for (var i = 0; i < ContentDiagnosticsCollector.MaxTotal + 3; i++)
        {
            options.Definitions.Add(DocumentHost.Text($"/d{i}.txt"));
        }

        var registry = new DocumentRegistry(
            Options.Create(options),
            host.Services.GetRequiredService<ReservedPathPolicy>()
        );
        var index = new WrappedIndex(host.Parts.Index) { OverrideResolve = _ => new RouteRedirect("/about", false) };
        var sink = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);

        await DocumentShadows.ReportAsync(registry, index, sink, ct);

        _ = await Assert.That(sink.GetEntries().Count).IsEqualTo(ContentDiagnosticsCollector.MaxTotal);
        _ = await Assert.That(sink.DroppedCount).IsEqualTo(3);
    }
}
