namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Xml.Linq;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The section overviews of every language in the sitemap, in agreement with the export (WP-209b).</summary>
public class SectionSitemapTests
{
    private static IReadOnlyList<CollectionDefinition> Docs() =>
        [
            new(
                "docs",
                "docs",
                new UrlPattern("/docs/{path}"),
                null,
                "PageLayout",
                ListingPlaces.None,
                2,
                PagingStyle.Path,
                "page"
            ),
        ];

    private static SeedPage Page(string path) => new(path, Path.GetFileNameWithoutExtension(path), "x");

    // English: sections guide (three entries, two overview pages), alpha, zeta and a draft-only one. German: guide and a
    // section that exists only in German. French has no docs at all.
    private static IReadOnlyList<SeedPage> Pages() =>
        [
            new("docs/index.md", "Docs", "x"),
            new("docs/guide/_index.md", "Guide", "intro"),
            Page("docs/guide/a.md"),
            Page("docs/guide/b.md"),
            Page("docs/guide/c.md"),
            Page("docs/zeta/z.md"),
            Page("docs/alpha/deep/q.md"),
            new("docs/drafty/d.md", "Drafty", "x", StandardSite.Meta(("draft", true))),
            new("de/docs/index.md", "Dokumente", "x"),
            Page("de/docs/guide/a.md"),
            Page("de/docs/guide/b.md"),
            Page("de/docs/guide/c.md"),
            Page("de/docs/nur-de/n.md"),
        ];

    private static Task<ExportHost> StartAsync(CancellationToken ct, bool serve = false, int? limit = null) =>
        ExportHost.StartAsync(
            Docs(),
            Pages(),
            languages: LocalizedSite.Languages,
            serve: serve,
            configureServices: (s, parts) =>
            {
                if (limit is { } l)
                {
                    _ = s.AddSingleton(new SitemapLimits(l));
                }
            },
            cancellationToken: ct
        );

    private static List<string> Locs(ExportHost host) =>
        [
            .. XDocument
                .Parse(File.ReadAllText(Path.Combine(host.Output, "sitemap.xml")))
                .Descendants()
                .Where(e => e.Name.LocalName == "loc")
                .Select(e => e.Value.Replace("https://example.test", string.Empty, StringComparison.Ordinal)),
        ];

    // Section overviews end in a slash; the overview of the collection itself and the items do not count.
    private static List<string> Sections(IEnumerable<string> locs, string prefix) =>
        [
            .. locs.Where(l =>
                l.StartsWith(prefix, StringComparison.Ordinal)
                && l.EndsWith('/', StringComparison.Ordinal)
                && l != prefix
            ),
        ];

    [Test]
    public async Task Sitemap_ListsTheSectionsOfTheDefaultLanguage_AfterTheOverview_BeforeTheItems_Sorted(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var locs = Locs(host);
        var sections = new[] { "/docs/alpha/", "/docs/alpha/deep/", "/docs/guide/", "/docs/zeta/" };
        _ = await Assert.That(locs).Contains("/docs/");
        foreach (var section in sections)
        {
            _ = await Assert.That(locs.Count(l => l == section)).IsEqualTo(1).Because(section);
        }

        var at = sections.Select(x => locs.IndexOf(x)).ToList();
        _ = await Assert.That(at).IsEquivalentTo(at.Order()).And.IsEquivalentTo(Enumerable.Range(at[0], 4));
        _ = await Assert.That(locs.IndexOf("/docs/")).IsLessThan(at[0]);
        _ = await Assert.That(at[3]).IsLessThan(locs.IndexOf("/docs/guide/a"));
    }

    [Test]
    public async Task Sitemap_ListsTheSectionsOfEveryOtherLanguage_AfterTheDefaultLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var locs = Locs(host);
        _ = await Assert
            .That(locs)
            .Contains("/de/docs/guide/")
            .And.Contains("/de/docs/nur-de/")
            .And.DoesNotContain("/docs/nur-de/")
            .And.DoesNotContain("/de/docs/zeta/")
            .And.DoesNotContain("/de/docs/alpha/");
        _ = await Assert.That(locs.Where(l => l.StartsWith("/fr/docs", StringComparison.Ordinal))).IsEmpty();
        _ = await Assert.That(locs.IndexOf("/docs/zeta/")).IsLessThan(locs.IndexOf("/de/docs/"));
        var firstGerman = locs.FindIndex(l => l.StartsWith("/de/", StringComparison.Ordinal));
        _ = await Assert
            .That(locs.Skip(firstGerman).Any(l => !l.StartsWith("/de/", StringComparison.Ordinal)))
            .IsFalse();
        var german = Sections(locs, "/de/docs/");
        _ = await Assert.That(german.IndexOf("/de/docs/nur-de/")).IsGreaterThan(german.IndexOf("/de/docs/guide/"));
        _ = await Assert.That(locs.IndexOf("/de/docs/nur-de/")).IsLessThan(locs.IndexOf("/de/docs/guide/a"));
    }

    [Test]
    public async Task Sitemap_ListsNoDraftOnlySection_NoPagingPage_NoFallbackPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var locs = Locs(host);
        _ = await Assert.That(locs.Any(l => l.Contains("drafty", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.Contains("/page/", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Count).IsEqualTo(locs.Distinct(StringComparer.Ordinal).Count());
    }

    [Test]
    public async Task Sitemap_ListsASingleLanguageSitesSections(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(
            Docs(),
            [.. Pages().Where(p => !p.Path.StartsWith("de/", StringComparison.Ordinal))],
            cancellationToken: ct
        );

        _ = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(Locs(host))
            .Contains("/docs/guide/")
            .And.Contains("/docs/alpha/deep/")
            .And.DoesNotContain("/docs/drafty/");
    }

    [Test]
    public async Task Sitemap_AndExport_AgreeExactly_ForEverySectionOverview(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, serve: true);
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        var files = LanguageExportTests.Files(host.Output);
        var listed = Sections(Locs(host), "/docs/");
        listed.AddRange(Sections(Locs(host), "/de/docs/"));
        _ = await Assert
            .That(listed)
            .IsEquivalentTo([
                "/docs/alpha/",
                "/docs/alpha/deep/",
                "/docs/guide/",
                "/docs/zeta/",
                "/de/docs/guide/",
                "/de/docs/nur-de/",
            ]);
        foreach (var address in listed)
        {
            var live = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            _ = await Assert.That((int)live.StatusCode).IsEqualTo(200).Because(address);
            _ = await Assert.That(files).Contains(address.TrimStart('/') + "index.html").Because(address);
        }

        // What the site does not serve is neither listed nor exported.
        foreach (var address in new[] { "/docs/drafty/", "/docs/nur-de/", "/de/docs/zeta/", "/fr/docs/guide/" })
        {
            var live = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            _ = await Assert.That((int)live.StatusCode).IsEqualTo(404).Because(address);
            _ = await Assert.That(files).DoesNotContain(address.TrimStart('/') + "index.html").Because(address);
        }
    }

    [Test]
    public async Task Sitemap_AtTheLimit_CutsTheSectionsOfTheLaterLanguagesFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var full = await StartAsync(ct);
        _ = await full.ExportAsync(cancellationToken: ct);
        var all = Locs(full);
        var cutAt = all.IndexOf("/docs/guide/") + 1;
        await using var cut = await StartAsync(ct, limit: cutAt);

        _ = await cut.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(Locs(cut)).IsEquivalentTo(all.Take(cutAt));
        _ = await Assert.That(Locs(cut)).DoesNotContain("/docs/zeta/").And.DoesNotContain("/de/docs/guide/");
    }
}
