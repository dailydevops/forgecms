namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class DocumentShadowingTests
{
    private static List<object?> L(params string[] values) => [.. values];

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        DocumentDefinition document,
        CancellationToken ct
    ) => DocumentHost.StartAsync(pages, new TestDocumentState(), [document], ct: ct);

    private static IEnumerable<string> ShadowWarnings(RoutingHost host) =>
        host
            .Parts.Logs.Entries.Where(e =>
                e.Level == LogLevel.Warning && e.Message.Contains("hides the document", StringComparison.Ordinal)
            )
            .Select(e => e.Message);

    [Test]
    public async Task PublishedPage_AtTheAddress_Wins_WithOneWarningNamingAddressAndFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/map.md", "Map", "page body", StandardSite.Meta(("permalink", "/map.txt")))],
            DocumentHost.Text("/map.txt"),
            ct
        );

        var first = await host.GetAsync("/map.txt", cancellationToken: ct);
        var second = await host.GetAsync("/map.txt", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Header("Content-Type")).StartsWith("text/html");
        _ = await Assert.That(first.Body).Contains("page body");
        _ = await Assert.That(second.Status).IsEqualTo(200);
        var warning = ShadowWarnings(host).Single();
        _ = await Assert.That(warning).Contains("/map.txt");
        _ = await Assert.That(warning).Contains("pages/map.md");
    }

    [Test]
    public async Task PageLocalFile_AtTheAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/docs/index.md", "Docs", "body"), new SeedPage("pages/docs/robots.txt", "file")],
            DocumentHost.Text("/docs/robots.txt"),
            ct
        );

        var response = await host.GetAsync("/docs/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("User-agent");
        _ = await Assert.That(ShadowWarnings(host).Single()).Contains("pages/docs/robots.txt");
    }

    [Test]
    public async Task Alias_AtTheAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("aliases", L("/map.xml"))))],
            DocumentHost.Xml("/map.xml"),
            ct
        );

        var response = await host.GetAsync("/map.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/about");
        _ = await Assert.That(ShadowWarnings(host).Single()).Contains("/map.xml");
    }

    [Test]
    public async Task DraftPage_AtTheAddress_DoesNotCount_TheDocumentIsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/secret.md",
                    "Secret",
                    "hidden draft",
                    StandardSite.Meta(("permalink", "/map.txt"), ("draft", true))
                ),
            ],
            DocumentHost.Text("/map.txt"),
            ct
        );

        var response = await host.GetAsync("/map.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Body).DoesNotContain("hidden draft");
        _ = await Assert.That(ShadowWarnings(host)).IsEmpty();
    }

    [Test]
    public async Task DraftAlias_AtTheAddress_DoesNotCount(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/secret.md",
                    "Secret",
                    "hidden",
                    StandardSite.Meta(("aliases", L("/map.xml")), ("draft", true))
                ),
            ],
            DocumentHost.Xml("/map.xml"),
            ct
        );

        var response = await host.GetAsync("/map.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("application/xml");
    }

    [Test]
    public async Task Overview_NextToTheDocument_IsUnaffected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(StandardSite.Pages(), DocumentHost.Xml("/posts/feed.xml"), ct);

        var document = await host.GetAsync("/posts/feed.xml", cancellationToken: ct);
        var overview = await host.GetAsync("/posts/", cancellationToken: ct);
        var paged = await host.GetAsync("/posts/page/2", cancellationToken: ct);
        var post = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        _ = await Assert.That(document.Header("Content-Type")).StartsWith("application/xml");
        foreach (var response in new[] { overview, paged, post })
        {
            _ = await Assert.That(response.Status).IsEqualTo(200);
            _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
        }
    }

    [Test]
    public async Task DocumentAddress_WithoutContent_IsServed_WithoutWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(StandardSite.Pages(), DocumentHost.Xml(), ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(ShadowWarnings(host)).IsEmpty();
    }

    [Test]
    public async Task DraftAlias_WhoseTargetIsRejected_LooksUnknown_TheDocumentIsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A draft alias that points at its own address is rejected and stays plainly not found.
        await using var host = await DocumentHost.StartAsync(
            StandardSite.Pages(),
            new TestDocumentState(),
            [DocumentHost.Xml("/map.xml")],
            services: s =>
            {
                var original = (IContentRouteIndex)
                    s.Single(d => d.ServiceType == typeof(IContentRouteIndex)).ImplementationInstance!;
                _ = s.AddSingleton<IContentRouteIndex>(
                    new WrappedIndex(original)
                    {
                        OverrideResolve = a => a == "/map.xml" ? new RouteRedirect("/map.xml", true) : null,
                    }
                );
            },
            ct: ct
        );

        var response = await host.GetAsync("/map.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).StartsWith("application/xml");
    }

    // A document address can never equal a real term address (those end with a slash), so the index is made to hold the
    // address for a term page or a term overview; the rule order of the resolver is what is tested.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TermPageOrOverview_AtTheAddress_Wins_WithOneWarning(bool page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RouteResolution held = page
            ? new TermRoute(TermKind.Tag, "dotnet", "DotNet")
            : new TermOverviewRoute(TermKind.Tag);
        await using var host = await DocumentHost.StartAsync(
            [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("tags", "dotnet")))],
            new TestDocumentState(),
            [DocumentHost.Xml("/map.xml")],
            services: s =>
            {
                var original = (IContentRouteIndex)
                    s.Single(d => d.ServiceType == typeof(IContentRouteIndex)).ImplementationInstance!;
                _ = s.AddSingleton<IContentRouteIndex>(
                    new WrappedIndex(original) { OverrideResolve = a => a == "/map.xml" ? held : null }
                );
            },
            ct: ct
        );

        var first = await host.GetAsync("/map.xml", cancellationToken: ct);
        var second = await host.GetAsync("/map.xml", cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Header("Content-Type")).StartsWith("text/html");
        _ = await Assert.That(first.Body).DoesNotContain("<urlset");
        _ = await Assert.That(second.Header("Content-Type")).StartsWith("text/html");
        _ = await Assert.That(ShadowWarnings(host).Single()).Contains("/map.xml");
    }
}
