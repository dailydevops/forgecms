namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentExportTests
{
    private static Task<ExportHost> StartAsync(
        TestDocumentState state,
        IReadOnlyList<SeedPage>? pages,
        DocumentDefinition[] documents,
        bool serve = false,
        CancellationToken ct = default
    ) =>
        ExportHost.StartStandardAsync(
            pages: pages,
            configureServices: (s, p) => DocumentHost.Register(s, state, documents),
            serve: serve,
            cancellationToken: ct
        );

    [Test]
    public async Task Export_WritesTheDocumentUnderItsFileName_AsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState(),
            null,
            [DocumentHost.Xml(), DocumentHost.Text("/robots.txt"), DocumentHost.Atom("/feeds/all.xml")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(result.Exported)
            .Contains("/sitemap.xml")
            .And.Contains("/robots.txt")
            .And.Contains("/feeds/all.xml");
        var bytes = await File.ReadAllBytesAsync(Path.Combine(host.Output, "sitemap.xml"), ct);
        var text = Encoding.UTF8.GetString(bytes);
        _ = await Assert
            .That(text)
            .IsEqualTo(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\"><url><loc>first</loc></url></urlset>"
            );
        _ = await Assert.That(bytes.Length).IsEqualTo(Encoding.UTF8.GetByteCount(text));
        _ = await Assert.That(XDocument.Parse(text).Root!.Name.LocalName).IsEqualTo("urlset");
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Output, "robots.txt"), ct))
            .IsEqualTo("User-agent: *\nfirst");
        _ = await Assert
            .That(XDocument.Load(Path.Combine(host.Output, "feeds", "all.xml")).Root!.Name.LocalName)
            .IsEqualTo("feed");
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "sitemap.xml"))).IsFalse();
    }

    [Test]
    public async Task Export_WritesTheDocumentsLast(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState(),
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/old.md", "Old", "x", StandardSite.Meta(("aliases", new List<object?> { "/gone" }))),
            ],
            [DocumentHost.Xml(), DocumentHost.Text("/robots.txt")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        // The core documents (feeds, sitemap) are written with the test documents; the test sitemap replaces the core one.
        _ = await Assert
            .That(result.Exported.TakeLast(4).ToArray())
            .IsEquivalentTo(["/feed.xml", "/rss.xml", "/robots.txt", "/sitemap.xml"]);
        _ = await Assert
            .That(result.Exported.ToList().IndexOf("/gone"))
            .IsLessThan(result.Exported.ToList().IndexOf("/robots.txt"));
    }

    [Test]
    public async Task Export_PublishedContentAtTheAddress_Wins_DocumentIsSkippedWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState(),
            [new SeedPage("pages/map.md", "Map", "page body", StandardSite.Meta(("permalink", "/map.txt")))],
            [DocumentHost.Text("/map.txt")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/map.txt");
        _ = await Assert.That(result.Exported).Contains("/map.txt");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "map.txt"))).IsFalse();
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Output, "map.txt", "index.html"), ct))
            .Contains("page body");
        _ = await Assert
            .That(host.Warnings.Single(w => w.Contains("'/map.txt'", StringComparison.Ordinal)))
            .Contains("pages/map.md");
    }

    [Test]
    public async Task Export_TermAddress_Wins_DocumentIsSkippedWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("tags", "dotnet")))],
            configureServices: (s, parts) =>
            {
                DocumentHost.Register(s, new TestDocumentState(), DocumentHost.Xml("/map.xml"));
                _ = s.AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                    new WrappedIndex(parts.Index)
                    {
                        OverrideResolve = a =>
                            a == "/map.xml"
                                ? new NetEvolve.ForgeCMS.Abstractions.Routing.TermOverviewRoute(
                                    NetEvolve.ForgeCMS.Abstractions.Templates.TermKind.Tag
                                )
                                : null,
                    }
                );
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/map.xml");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "map.xml"))).IsFalse();
        _ = await Assert
            .That(host.Warnings.Single(w => w.Contains("'/map.xml'", StringComparison.Ordinal)))
            .Contains("overview of the tags");
    }

    [Test]
    public async Task Export_DraftAtTheAddress_DoesNotCount_AndNeverLeaks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState(),
            [
                new SeedPage(
                    "pages/secret.md",
                    "Secret",
                    "hidden draft",
                    StandardSite.Meta(("permalink", "/map.txt"), ("draft", true))
                ),
            ],
            [DocumentHost.Text("/map.txt")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).DoesNotContain("/map.txt");
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Output, "map.txt"), ct))
            .IsEqualTo("User-agent: *\nfirst");
        foreach (var file in Directory.EnumerateFiles(host.Output, "*", SearchOption.AllDirectories))
        {
            _ = await Assert.That(await File.ReadAllTextAsync(file, ct)).DoesNotContain("hidden draft");
        }
    }

    [Test]
    public async Task Export_NeverWritesOverAnAlreadyWrittenFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The file of the second document would need the first document's file to be a directory.
        await using var host = await StartAsync(
            new TestDocumentState(),
            null,
            [DocumentHost.Xml("/a.xml"), DocumentHost.Text("/a.xml/b.txt")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/a.xml");
        _ = await Assert.That(result.Skipped).Contains("/a.xml/b.txt");
        _ = await Assert.That(await File.ReadAllTextAsync(Path.Combine(host.Output, "a.xml"), ct)).StartsWith("<?xml");
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("/a.xml/b.txt", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_FailedRender_GoesToTheFailedList_AndWritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState { Fail = true },
            null,
            [DocumentHost.Xml(), DocumentHost.Text("/robots.txt")],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/sitemap.xml").And.Contains("/robots.txt");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "sitemap.xml"))).IsFalse();
        _ = await Assert.That(result.Exported).Contains("/about");
    }

    [Test]
    public async Task Export_DocumentWithoutAComponent_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, p) =>
            {
                _ = s.AddSingleton(new TestDocumentState());
                _ = s.AddForgeDocument(DocumentHost.Xml());
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/sitemap.xml");
        _ = await Assert.That(result.Failed).IsEmpty();
    }

    [Test]
    public async Task Export_StillRefusesAnUploadedXmlFile_AtOtherAddresses(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            new TestDocumentState(),
            [new SeedPage("pages/docs/index.md", "Docs", "x"), new SeedPage("pages/docs/data.xml", "xml")],
            [DocumentHost.Xml()],
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "docs", "data.xml"))).IsFalse();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "sitemap.xml"))).IsTrue();
        _ = await Assert.That(result.Exported).Contains("/sitemap.xml");
    }

    private static void WrapRenderer(IServiceCollection s, Func<RenderTarget, byte[]?> over) =>
        s.AddScoped<IPageRenderer>(sp => new WrappedRenderer(ActivatorUtilities.CreateInstance<PageRenderer>(sp))
        {
            Override = over,
        });

    [Test]
    public async Task Export_DocumentLargerThanTheLimit_IsFailed_NotWritten_AndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, p) =>
            {
                DocumentHost.Register(s, new TestDocumentState(), DocumentHost.Xml(), DocumentHost.Text("/robots.txt"));
                WrapRenderer(s, t =>
                    t is DocumentTarget { Document.Address: "/sitemap.xml" }
                        ? new byte[StaticExporter.MaxFileBytes + 1]
                        : null
                );
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/sitemap.xml");
        _ = await Assert.That(result.Exported).DoesNotContain("/sitemap.xml").And.Contains("/robots.txt");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "sitemap.xml"))).IsFalse();
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_CanceledWhileRenderingADocument_Propagates_AndIsNotCountedAsFailed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, p) =>
            {
                DocumentHost.Register(s, new TestDocumentState(), DocumentHost.Xml());
                WrapRenderer(s, t =>
                {
                    if (t is DocumentTarget)
                    {
                        cts.Cancel();
                        cts.Token.ThrowIfCancellationRequested();
                    }

                    return null;
                });
            },
            cancellationToken: ct
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "sitemap.xml"))).IsFalse();
    }

    [Test]
    public async Task Export_DocumentWhoseFilePathIsTooLong_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The address is valid (at most 200 characters), but the output path would pass the path limit of the export.
        var address = "/" + new string('a', 195) + ".xml";
        await using var host = await StartAsync(new TestDocumentState(), null, [DocumentHost.Xml(address)], ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains(address);
        _ = await Assert.That(result.Exported).DoesNotContain(address);
        _ = await Assert
            .That(host.Warnings.Any(w => w.Contains("not a valid output address", StringComparison.Ordinal)))
            .IsTrue();
    }
}
