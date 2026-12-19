namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export of a site with several languages (WP-211d).</summary>
public partial class LanguageExportTests
{
    [GeneratedRegex("href=\"(/[^\"/][^\"]*|/)\"")]
    private static partial Regex InternalLink();

    internal static Task<ExportHost> StartAsync(
        CancellationToken ct,
        MissingTranslationMode missing = MissingTranslationMode.Fallback,
        IReadOnlyList<SeedPage>? pages = null,
        bool serve = false,
        Action<IServiceCollection, Routing.RoutingHostParts>? configureServices = null
    ) =>
        ExportHost.StartAsync(
            StandardSite.Collections(),
            pages ?? LocalizedSite.Pages(),
            languages: LocalizedSite.Languages,
            missing: missing,
            serve: serve,
            configureServices: configureServices,
            cancellationToken: ct
        );

    internal static List<string> Files(string root) =>
        [
            .. Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];

    private static string Read(ExportHost host, string file) =>
        File.ReadAllText(Path.Combine(host.Output, file.Replace('/', Path.DirectorySeparatorChar)));

    private static List<string> SitemapLocs(ExportHost host) =>
        [
            .. XDocument
                .Parse(Read(host, "sitemap.xml"))
                .Descendants()
                .Where(e => e.Name.LocalName == "loc")
                .Select(e => e.Value.Replace("https://example.test", string.Empty, StringComparison.Ordinal)),
        ];

    private static readonly (string Path, byte Value)[] AssetFiles =
    [
        ("pages/docs/guide/pic.png", 1),
        ("de/pages/docs/guide/pic.png", 9),
        ("pages/docs/hidden/file.png", 2),
    ];

    private static async Task<Action<IServiceCollection, Routing.RoutingHostParts>> WithAssetsAsync(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        foreach (var (path, value) in AssetFiles)
        {
            _ = await assets.SaveAsync(new AssetPath(path), new MemoryStream([value]), "image/png", null, ct);
        }

        return (s, _) => s.AddSingleton<IAssetStore>(assets);
    }

    private static IReadOnlyList<SeedPage> PagesWithGermanGuide() =>
        [
            .. LocalizedSite.Pages(),
            new SeedPage("de/pages/docs/guide/index.md", "Anleitung", "Text"),
            new SeedPage("de/pages/docs/guide/pic.png", "pic"),
        ];

    [Test]
    public async Task Export_WritesEveryLanguage_WithOverviewsPagingAndTerms(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var files = Files(host.Output);
        _ = await Assert
            .That(files)
            .Contains("de/about/index.html")
            .And.Contains("de/impressum/index.html")
            .And.Contains("de/stellen/index.html")
            .And.Contains("de/posts/index.html")
            .And.Contains("de/posts/page/2/index.html")
            .And.Contains("de/posts/beitrag-1/index.html")
            .And.Contains("de/tags/index.html")
            .And.Contains("de/tags/nachrichten/index.html")
            .And.Contains("posts/index.html")
            .And.Contains("tags/news/index.html");
        // Overviews and terms have no fallback: French has none of its own.
        _ = await Assert.That(files).DoesNotContain("fr/posts/index.html").And.DoesNotContain("fr/tags/index.html");
        _ = await Assert.That(Read(host, "de/posts/index.html")).Contains("Beitrag").And.DoesNotContain("Post 1");
        _ = await Assert.That(Read(host, "de/tags/index.html")).Contains("nachrichten").And.DoesNotContain("news");
    }

    [Test]
    public async Task Export_FallbackPage_IsWrittenAsTheLiveSiteServesIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var page = Read(host, "de/contact/index.html");
        _ = await Assert.That(page).Contains("English contact").And.Contains("<html lang=\"en\">");
        _ = await Assert.That(page).Contains("<link rel=\"canonical\" href=\"https://example.test/contact\" />");
        _ = await Assert.That(Files(host.Output)).Contains("fr/about/index.html").And.Contains("fr/index.html");
        // A translation under another address keeps the default page away from the prefixed address.
        _ = await Assert.That(Files(host.Output)).DoesNotContain("de/jobs/index.html");
    }

    [Test]
    public async Task Export_DraftTranslation_IsNeverWrittenOrNamed_AndTheFallbackIsWrittenInstead(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(Read(host, "de/team/index.html")).Contains("English team");
        foreach (
            var file in Files(host.Output)
                .Where(f =>
                    f.EndsWith(".html", StringComparison.Ordinal) || f.EndsWith(".xml", StringComparison.Ordinal)
                )
        )
        {
            var text = Read(host, file);
            _ = await Assert
                .That(text)
                .DoesNotContain("Team DE")
                .And.DoesNotContain("Deutsch team")
                .And.DoesNotContain("team.de");
        }

        _ = await Assert
            .That(
                result
                    .Exported.Concat(result.Skipped)
                    .Concat(result.Failed)
                    .Any(n => n.Contains("team.de", StringComparison.Ordinal))
            )
            .IsFalse();
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("team.de", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(SitemapLocs(host)).DoesNotContain("/de/team");
    }

    [Test]
    public async Task Export_NotFoundMode_WritesNoFallbackPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            ct,
            MissingTranslationMode.NotFound,
            configureServices: await WithAssetsAsync(ct)
        );

        _ = await host.ExportAsync(cancellationToken: ct);

        var files = Files(host.Output);
        _ = await Assert.That(files).Contains("de/about/index.html").And.Contains("about/index.html");
        _ = await Assert
            .That(files)
            .DoesNotContain("de/contact/index.html")
            .And.DoesNotContain("de/team/index.html")
            .And.DoesNotContain("de/docs/guide/pic.png");
        _ = await Assert.That(files.Any(f => f.StartsWith("fr/", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Export_PageLocalFiles_FallbackUnderThePrefix_LanguageFileWins_DraftFilesAreNotWritten(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            ct,
            pages: PagesWithGermanGuide(),
            configureServices: await WithAssetsAsync(ct)
        );

        _ = await host.ExportAsync(cancellationToken: ct);

        var files = Files(host.Output);
        _ = await Assert.That(files).Contains("docs/guide/pic.png").And.Contains("fr/docs/guide/pic.png");
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Path.Combine(host.Output, "fr", "docs", "guide", "pic.png"), ct))
            .IsEquivalentTo(new byte[] { 1 });
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Path.Combine(host.Output, "de", "docs", "guide", "pic.png"), ct))
            .IsEquivalentTo(new byte[] { 9 });
        _ = await Assert
            .That(files)
            .DoesNotContain("de/docs/hidden/file.png")
            .And.DoesNotContain("fr/docs/hidden/file.png")
            .And.DoesNotContain("docs/hidden/file.png");
    }

    [Test]
    public async Task Export_AgreesWithTheLiveSite_ForEveryLanguageAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            ct,
            pages: PagesWithGermanGuide(),
            serve: true,
            configureServices: await WithAssetsAsync(ct)
        );
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        var checkedPages = 0;
        foreach (
            var file in Files(host.Output)
                .Where(f => f.EndsWith("/index.html", StringComparison.Ordinal) || f == "index.html")
        )
        {
            var address = "/" + file[..^"index.html".Length];
            var live = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            // The site moves the form with a trailing slash of a page to the one without.
            if (live.Headers.Location is { } moved)
            {
                live = await client.GetAsync(moved, ct);
            }

            _ = await Assert.That((int)live.StatusCode).IsEqualTo(200).Because(address);
            _ = await Assert
                .That(Read(host, file))
                .IsEqualTo(await live.Content.ReadAsStringAsync(ct))
                .Because(address);
            checkedPages++;
        }

        foreach (var file in new[] { "fr/docs/guide/pic.png", "de/docs/guide/pic.png" })
        {
            var live = await client.GetByteArrayAsync(new Uri("/" + file, UriKind.Relative), ct);
            _ = await Assert
                .That(await File.ReadAllBytesAsync(Path.Combine(host.Output, file), ct))
                .IsEquivalentTo(live);
        }

        _ = await Assert.That(checkedPages).IsGreaterThan(25);
    }

    [Test]
    public async Task Export_AllInternalLinks_PointToExportedFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        foreach (var file in Files(host.Output).Where(f => f.EndsWith(".html", StringComparison.Ordinal)))
        {
            foreach (Match match in InternalLink().Matches(Read(host, file)))
            {
                var target = match.Groups[1].Value.TrimStart('/').TrimEnd('/');
                var exists =
                    File.Exists(Path.Combine(host.Output, target))
                    || File.Exists(Path.Combine(host.Output, target, "index.html"));
                _ = await Assert.That(exists).IsTrue().Because($"{match.Groups[1].Value} in {file}");
            }
        }
    }

    [Test]
    public async Task Sitemap_ListsEveryLanguageOnce_DefaultFirst_WithoutFallbackPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var locs = SitemapLocs(host);
        _ = await Assert.That(locs.Count).IsEqualTo(locs.Distinct(StringComparer.Ordinal).Count());
        _ = await Assert
            .That(locs)
            .Contains("/de/about")
            .And.Contains("/de/stellen")
            .And.Contains("/de/posts/")
            .And.Contains("/de/posts/beitrag-1")
            .And.Contains("/de/tags/")
            .And.Contains("/de/tags/nachrichten/");
        _ = await Assert.That(locs).DoesNotContain("/de/contact").And.DoesNotContain("/de/team");
        _ = await Assert.That(locs.Any(l => l.StartsWith("/fr", StringComparison.Ordinal))).IsFalse();
        var firstGerman = locs.FindIndex(l => l.StartsWith("/de/", StringComparison.Ordinal));
        _ = await Assert
            .That(locs.Skip(firstGerman).Any(l => !l.StartsWith("/de/", StringComparison.Ordinal)))
            .IsFalse();
        _ = await Assert.That(Read(host, "sitemap.xml")).DoesNotContain("xhtml");
    }

    [Test]
    public async Task Sitemap_AtTheLimit_DropsTheLaterLanguagesFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var full = await StartAsync(ct);
        _ = await full.ExportAsync(cancellationToken: ct);
        var all = SitemapLocs(full);
        var defaults = all.Count(l => !l.StartsWith("/de/", StringComparison.Ordinal));
        await using var cut = await StartAsync(ct, configureServices: (s, _) =>
            s.AddSingleton(new SitemapLimits(defaults + 2))
        );

        _ = await cut.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(SitemapLocs(cut)).IsEquivalentTo(all.Take(defaults + 2));
        _ = await Assert
            .That(cut.Warnings.Any(w => w.Contains("lists only the first", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Export_SectionOverviews_AreWrittenPerLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        IReadOnlyList<CollectionDefinition> docs =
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
        var pages = new List<SeedPage>
        {
            new("docs/guide/_index.md", "Guide", "intro"),
            new("de/docs/guide/_index.md", "Anleitung", "Einleitung"),
        };
        foreach (var n in (string[])["a", "b", "c"])
        {
            pages.Add(new SeedPage($"docs/guide/{n}.md", n, "x"));
            pages.Add(new SeedPage($"de/docs/guide/{n}.md", n, "x"));
        }

        await using var host = await ExportHost.StartAsync(
            docs,
            pages,
            languages: LocalizedSite.Languages,
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(Files(host.Output))
            .Contains("docs/guide/index.html")
            .And.Contains("docs/guide/page/2/index.html")
            .And.Contains("de/docs/guide/index.html")
            .And.Contains("de/docs/guide/page/2/index.html");
        _ = await Assert
            .That(Files(host.Output).Any(f => f.StartsWith("fr/docs/guide/index", StringComparison.Ordinal)))
            .IsFalse();
    }
}
