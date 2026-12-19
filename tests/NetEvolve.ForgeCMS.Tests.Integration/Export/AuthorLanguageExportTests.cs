namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The author pages and the author overview of every language in export and sitemap (WP-214b).</summary>
public partial class AuthorLanguageExportTests
{
    [GeneratedRegex("href=\"(/[^\"/][^\"]*|/)\"")]
    private static partial Regex InternalLink();

    private static SeedPage Profile(string path, string id) =>
        new(path, id, "profile body", StandardSite.Meta(("name", $"Name of {id}")));

    private static SeedPage Post(string path, int n, params string[] authors) =>
        new(
            path,
            $"Author post {n}",
            "x",
            StandardSite.Meta(("authors", authors.Cast<object?>().ToList())),
            StandardSite.Day.AddDays(n)
        );

    // jane: own German profile and three German posts (two pages); joe: German posts but only the default profile;
    // solo: default profile only, no post anywhere; frau: own German profile but no post.
    private static IReadOnlyList<SeedPage> Pages() =>
        [
            .. LocalizedSite.Pages(),
            Profile("authors/jane.md", "jane"),
            Profile("de/authors/jane.md", "jane-de"),
            Profile("authors/joe.md", "joe"),
            Profile("authors/solo.md", "solo"),
            Profile("authors/frau.md", "frau"),
            Profile("de/authors/frau.md", "frau-de"),
            Post("posts/a-1.md", 1, "jane", "joe"),
            Post("de/posts/b-1.md", 1, "jane"),
            Post("de/posts/b-2.md", 2, "jane"),
            Post("de/posts/b-3.md", 3, "jane", "joe"),
        ];

    private static Task<ExportHost> StartAsync(CancellationToken ct, bool serve = false, int? limit = null) =>
        LanguageExportTests.StartAsync(ct, pages: Pages(), serve: serve, configureServices: (s, parts) =>
        {
            _ = s.Configure<ForgeCmsOptions>(o => o.TermPageSize = 2);
            if (limit is { } l)
            {
                _ = s.AddSingleton(new SitemapLimits(l));
            }
        });

    private static List<string> Locs(ExportHost host) =>
        [
            .. XDocument
                .Parse(File.ReadAllText(Path.Combine(host.Output, "sitemap.xml")))
                .Descendants()
                .Where(e => e.Name.LocalName == "loc")
                .Select(e => e.Value.Replace("https://example.test", string.Empty, StringComparison.Ordinal)),
        ];

    [Test]
    public async Task Export_WritesTheAuthorPagesAndTheOverviewOfEveryLanguage_WithPaging(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var files = LanguageExportTests.Files(host.Output);
        _ = await Assert
            .That(files)
            .Contains("authors/index.html")
            .And.Contains("authors/jane/index.html")
            .And.Contains("de/authors/index.html")
            .And.Contains("de/authors/jane/index.html")
            .And.Contains("de/authors/jane/page/2/index.html")
            .And.Contains("de/authors/joe/index.html")
            .And.DoesNotContain("authors/jane/page/2/index.html");
    }

    [Test]
    public async Task Export_AuthorWithOwnProfileButNoPosts_IsWritten_AuthorWithNothing_IsNot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var files = LanguageExportTests.Files(host.Output);
        _ = await Assert
            .That(files)
            .Contains("de/authors/frau/index.html")
            .And.DoesNotContain("de/authors/solo/index.html")
            .And.Contains("authors/solo/index.html");
        var locs = Locs(host);
        _ = await Assert.That(locs).Contains("/de/authors/frau/").And.DoesNotContain("/de/authors/solo/");
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Output, "de/authors/index.html"), ct))
            .DoesNotContain("/de/authors/solo/");
    }

    [Test]
    public async Task LanguageWithoutAuthorContent_HasNoAuthorPagesAndNoOverview_InExportAndSitemap(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, serve: true);
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(
                LanguageExportTests.Files(host.Output).Where(f => f.StartsWith("fr/authors", StringComparison.Ordinal))
            )
            .IsEmpty();
        _ = await Assert.That(Locs(host).Where(l => l.StartsWith("/fr/authors", StringComparison.Ordinal))).IsEmpty();
        foreach (var address in new[] { "/fr/authors/", "/fr/authors/jane/" })
        {
            var live = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            _ = await Assert.That((int)live.StatusCode).IsEqualTo(404).Because(address);
        }
    }

    [Test]
    public async Task Export_AgreesWithTheLiveSite_ForEveryAuthorAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, serve: true);
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        var seen = 0;
        foreach (
            var file in LanguageExportTests
                .Files(host.Output)
                .Where(f =>
                    f.EndsWith("/index.html", StringComparison.Ordinal)
                    && f.Contains("authors/", StringComparison.Ordinal)
                )
        )
        {
            var address = "/" + file[..^"index.html".Length];
            var live = await client.GetAsync(new Uri(address, UriKind.Relative), ct);
            _ = await Assert.That((int)live.StatusCode).IsEqualTo(200).Because(address);
            _ = await Assert
                .That(await File.ReadAllTextAsync(Path.Combine(host.Output, file), ct))
                .IsEqualTo(await live.Content.ReadAsStringAsync(ct))
                .Because(address);
            seen++;
        }

        _ = await Assert.That(seen).IsGreaterThanOrEqualTo(6);
    }

    [Test]
    public async Task Export_AuthorLinks_PointToExportedFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        foreach (
            var file in LanguageExportTests.Files(host.Output).Where(f => f.EndsWith(".html", StringComparison.Ordinal))
        )
        {
            foreach (
                Match match in InternalLink().Matches(await File.ReadAllTextAsync(Path.Combine(host.Output, file), ct))
            )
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
    public async Task Sitemap_ListsEachAuthorPageOfEachLanguageOnce_DefaultFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        _ = await host.ExportAsync(cancellationToken: ct);

        var locs = Locs(host);
        _ = await Assert.That(locs.Count).IsEqualTo(locs.Distinct(StringComparer.Ordinal).Count());
        _ = await Assert
            .That(locs)
            .Contains("/authors/")
            .And.Contains("/authors/jane/")
            .And.Contains("/de/authors/")
            .And.Contains("/de/authors/jane/")
            .And.Contains("/de/authors/joe/")
            .And.DoesNotContain("/de/authors/jane/page/2/");
        _ = await Assert.That(locs.IndexOf("/authors/jane/")).IsLessThan(locs.IndexOf("/de/authors/"));
        // The default language comes completely first.
        var firstGerman = locs.FindIndex(l => l.StartsWith("/de/", StringComparison.Ordinal));
        _ = await Assert
            .That(locs.Skip(firstGerman).Any(l => !l.StartsWith("/de/", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task Sitemap_ListsOnlyWhatTheLiveSiteServes_ForEveryLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, serve: true);
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        foreach (var loc in Locs(host).Where(l => l.Contains("/authors/", StringComparison.Ordinal)))
        {
            var live = await client.GetAsync(new Uri(loc, UriKind.Relative), ct);
            _ = await Assert.That((int)live.StatusCode).IsEqualTo(200).Because(loc);
        }
    }

    [Test]
    public async Task Sitemap_AtTheLimit_CutsTheAuthorPagesOfTheLaterLanguagesFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var full = await StartAsync(ct);
        _ = await full.ExportAsync(cancellationToken: ct);
        var all = Locs(full);
        var cutAt = all.IndexOf("/de/authors/jane/") + 1;
        await using var cut = await StartAsync(ct, limit: cutAt);

        _ = await cut.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(Locs(cut)).IsEquivalentTo(all.Take(cutAt));
        _ = await Assert.That(Locs(cut)).DoesNotContain("/de/authors/joe/");
    }
}
