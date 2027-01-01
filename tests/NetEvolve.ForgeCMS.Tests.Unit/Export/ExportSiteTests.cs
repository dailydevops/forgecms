namespace NetEvolve.ForgeCMS.Tests.Unit.Export;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Tests.Unit.Site;
using NetEvolve.ForgeCMS.Theming;

public class ExportSiteTests
{
    private const string Xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    [Test]
    public async Task Export_WritesThePublishedAddressesOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(ct: ct);

        var result = await host.ExportAsync(ct: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Skipped).IsEquivalentTo(new List<string> { "/_content" });
        _ = await Assert
            .That(string.Join(' ', host.Files()))
            .IsEqualTo(
                "about/index.html categories/index.html categories/news/index.html feed.xml index.html "
                    + "posts/first/index.html posts/index.html posts/page/2/index.html posts/second/index.html "
                    + "posts/third/index.html robots.txt rss.xml sitemap.xml tags/dotnet/index.html tags/index.html"
            );
        var everything = string.Concat(host.Files().Select(host.Read));
        _ = await Assert.That(everything).DoesNotContain("classified");
        _ = await Assert.That(everything).DoesNotContain("secret");
        _ = await Assert.That(everything).DoesNotContain("Hidden post");
        _ = await Assert.That(host.Read("about/index.html")).Contains("<p>Hello <strong>world</strong>.</p>");
        _ = await Assert
            .That(host.Read("about/index.html"))
            .Contains("<title>About us &#x2013; Synthetic Site</title>");
        _ = await Assert.That(host.Read("index.html")).Contains("<title>Synthetic Site</title>");
        _ = await Assert
            .That(host.Read("posts/index.html"))
            .Contains("<span>Page 1 of 2</span><a rel=\"next\" href=\"/posts/page/2\">Next</a>");
        _ = await Assert.That(host.Read("posts/page/2/index.html")).Contains("href=\"/posts/first\"");
        _ = await Assert.That(host.Read("posts/page/2/index.html")).DoesNotContain("href=\"/posts/third\"");
        _ = await Assert.That(host.Read("tags/index.html")).Contains("<a href=\"/tags/dotnet/\">DotNet</a> (2)");
        _ = await Assert.That(host.Read("categories/news/index.html")).Contains("href=\"/posts/first\"");
        _ = await Assert
            .That(host.Read("posts/second/index.html"))
            .Contains("<a href=\"/posts/third\" rel=\"next\">Third post</a>");
        _ = await Assert
            .That(host.Read("posts/second/index.html"))
            .Contains("<a href=\"/posts/first\" rel=\"prev\">First post</a>");
    }

    [Test]
    public async Task Export_WritesFeedsSitemapAndRobots(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(configure: b => b.AddForgeCmsPlugin<Crawlers>(), ct: ct);

        _ = await host.ExportAsync(ct: ct);

        _ = await Assert
            .That(host.Read("robots.txt").Replace("\r", "", StringComparison.Ordinal).Trim())
            .IsEqualTo(
                "User-agent: *\nDisallow: /drafts/\nAllow: /drafts/ok\n\nSitemap: https://example.test/sitemap.xml"
            );
        _ = await Assert
            .That(host.Read("sitemap.xml").Trim())
            .IsEqualTo(
                Xml
                    + "<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">"
                    + Url("")
                    + Url("posts/")
                    + Url("about")
                    + Url("posts/first", "2026-03-02")
                    + Url("posts/second", "2026-03-03")
                    + Url("posts/third", "2026-03-04")
                    + Url("tags/")
                    + Url("tags/dotnet/")
                    + Url("categories/")
                    + Url("categories/news/")
                    + "</urlset>"
            );
        var atom = host.Read("feed.xml");
        _ = await Assert.That(atom).Contains("<updated>2026-03-04T00:00:00Z</updated><author>");
        _ = await Assert.That(atom).Contains("<summary type=\"text\">Summary one</summary>");
        _ = await Assert
            .That(atom.IndexOf("Third post", StringComparison.Ordinal))
            .IsLessThan(atom.IndexOf("Second post", StringComparison.Ordinal));
        _ = await Assert.That(atom).DoesNotContain("Hidden");
        var rss = host.Read("rss.xml");
        _ = await Assert.That(rss).Contains("<lastBuildDate>Wed, 04 Mar 2026 00:00:00 GMT</lastBuildDate>");
        _ = await Assert.That(rss).Contains("<link>https://example.test/posts/third</link>");
    }

    private static Dictionary<string, object?> Tagged(string tag) => new() { ["tags"] = new List<string> { tag } };

    private static string Url(string path, string? modified = null) =>
        $"<url><loc>https://example.test/{path}</loc>"
        + (modified is null ? "" : $"<lastmod>{modified}T00:00:00Z</lastmod>")
        + "</url>";

    [Test]
    public async Task Export_LimitsTheFeedAndCutsLongSummariesBetweenCharacters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var summary = new string('a', 499) + "\U0001F600 tail";
        await using var host = await SiteHost.StartAsync(
            [
                new("posts/old.md", "Old", "x", null, SiteHost.Day),
                new("posts/new.md", "New", "x", new() { ["summary"] = summary }, SiteHost.Day.AddDays(2)),
                new("posts/mid.md", "Mid", "x", new() { ["summary"] = "  " }, SiteHost.Day.AddDays(1)),
                new("posts/undated.md", "Undated", "x"),
            ],
            b => b.Services.Configure<ForgeCmsOptions>(o => o.FeedEntryCount = 2),
            ct: ct
        );

        _ = await host.ExportAsync(ct: ct);

        var atom = host.Read("feed.xml");
        _ = await Assert.That(atom).Contains("<title type=\"text\">New</title>");
        _ = await Assert.That(atom).Contains("<title type=\"text\">Mid</title>");
        _ = await Assert.That(atom).DoesNotContain(">Old<");
        _ = await Assert.That(atom).DoesNotContain("Undated");
        _ = await Assert.That(atom).Contains($"<summary type=\"text\">{new string('a', 499)}</summary>");
        _ = await Assert.That(atom.Split("<summary").Length).IsEqualTo(2);
    }

    [Test]
    public async Task Export_OfAnEmptySite_HasAFeedWithoutClock(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync([new("pages/index.md", "Welcome", "x")], ct: ct);

        var result = await host.ExportAsync(ct: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(host.Read("feed.xml")).Contains("<updated>1970-01-01T00:00:00Z</updated>");
        _ = await Assert.That(host.Read("feed.xml")).DoesNotContain("<entry>");
        _ = await Assert.That(host.Read("sitemap.xml")).DoesNotContain("tags");
    }

    [Test]
    public async Task Export_IntoAForeignDirectory_NeedsOverwriteAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(ct: ct);
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "about"));
        var foreign = Path.Combine(host.Output, "foreign.txt");
        await File.WriteAllTextAsync(foreign, "keep", ct);
        await File.WriteAllTextAsync(Path.Combine(host.Output, "about", "index.html"), "old", ct);

        _ = await Assert.That(() => host.ExportAsync(ct: ct)).Throws<InvalidOperationException>();
        _ = await Assert.That(host.Files()).Count().IsEqualTo(2);

        _ = await host.ExportAsync(true, ct);

        _ = await Assert.That(await File.ReadAllTextAsync(foreign, ct)).IsEqualTo("keep");
        _ = await Assert.That(host.Read("about/index.html")).Contains("About us");
        _ = await Assert.That(host.Files().Any(f => f.EndsWith(".tmp", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Export_NeverWritesThroughASymbolicLink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(ct: ct);
        var outside = Path.Combine(Path.GetDirectoryName(host.Output)!, "outside");
        _ = Directory.CreateDirectory(outside);
        _ = Directory.CreateDirectory(host.Output);
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Output, "about"), outside);
        var target = Path.Combine(outside, "feed.xml");
        await File.WriteAllTextAsync(target, "untouched", ct);
        _ = File.CreateSymbolicLink(Path.Combine(host.Output, "feed.xml"), target);

        var result = await host.ExportAsync(true, ct);

        _ = await Assert.That(result.Failed).IsEquivalentTo(new List<string> { "/about", "/feed.xml" });
        _ = await Assert.That(await File.ReadAllTextAsync(target, ct)).IsEqualTo("untouched");
        _ = await Assert.That(Directory.GetFiles(outside)).HasSingleItem();
    }

    [Test]
    public async Task Export_CopiesPlainMediaAndPageFilesButNoActiveContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(ct: ct);
        foreach (var name in new[] { "media/logo.png", "media/sub/a.pdf", "media/page.html", "media/x.svg" })
        {
            _ = await host.Assets.SaveAsync(
                new AssetPath(name),
                new MemoryStream(Encoding.UTF8.GetBytes(name)),
                "image/png",
                null,
                ct
            );
        }

        var result = await host.ExportAsync(ct: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(host.Read("media/logo.png")).IsEqualTo("media/logo.png");
        _ = await Assert.That(host.Read("media/sub/a.pdf")).IsEqualTo("media/sub/a.pdf");
        _ = await Assert.That(host.Files()).DoesNotContain("media/page.html");
        _ = await Assert.That(host.Files()).DoesNotContain("media/x.svg");
        _ = await Assert.That(result.Skipped).Contains("/media/page.html");
    }

    [Test]
    public async Task Export_OfASiteWithTwoLanguages_KeepsEachLanguageUnderItsAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SiteHost.StartAsync(
            [
                new("pages/index.md", "Welcome", "english start"),
                new("pages/index.de.md", "Willkommen", "deutscher start"),
                new("pages/about.md", "About us", "english only"),
                new("posts/news.md", "News", "english news", Tagged("A"), SiteHost.Day),
                new("posts/news.de.md", "Neues", "deutsche news", Tagged("B"), SiteHost.Day),
            ],
            site: s => new SiteConfiguration(
                s.Title,
                s.BaseUrl,
                s.Collections,
                null,
                "en",
                [new SiteLanguage("en"), new SiteLanguage("de", "Deutsch")],
                MissingTranslationMode.Fallback
            ),
            ct: ct
        );

        var result = await host.ExportAsync(ct: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(host.Read("about/index.html")).Contains("<html lang=\"en\">");
        _ = await Assert.That(host.Read("de/index.html")).Contains("deutscher start");
        _ = await Assert.That(host.Read("de/index.html")).Contains("<html lang=\"de\">");
        _ = await Assert.That(host.Read("de/about/index.html")).Contains("english only");
        _ = await Assert.That(host.Read("de/tags/b/index.html")).Contains("Neues");
        _ = await Assert.That(host.Files()).DoesNotContain("de/tags/a/index.html");
        var sitemap = host.Read("sitemap.xml");
        _ = await Assert.That(sitemap).Contains("<loc>https://example.test/de/</loc>");
        _ = await Assert.That(sitemap).Contains("<loc>https://example.test/de/tags/b/</loc>");
        _ = await Assert.That(sitemap).DoesNotContain("https://example.test/de/about");
    }
}
