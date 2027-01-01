namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SitemapTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static string Abs(string address) => FeedsHost.Base + address;

    [Test]
    public async Task Sitemap_ValidatesAgainstTheProtocolSchema_AndListsPublicAddressesOnly(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages(3))
        {
            new(
                "pages/moved.md",
                "Moved",
                "x",
                Meta(
                    ("aliases", new List<object?> { "/old-moved" }),
                    ("tags", new List<object?> { "dotnet", "Web API" })
                )
            ),
            new("pages/logo.png", "logo"),
            new("posts/cat.md", "Categorized", "x", Meta(("categories", "News"), ("tags", "dotnet")), StandardSite.Day),
        };
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var locs = FeedsHost.Locs(response.Body).ToList();

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("application/xml; charset=utf-8");
        _ = await Assert.That(FeedsHost.ValidateSitemap(response.Body)).IsEmpty();
        _ = await Assert
            .That(locs)
            .Contains(Abs("/"))
            .And.Contains(Abs("/about"))
            .And.Contains(Abs("/moved"))
            .And.Contains(Abs("/posts/"))
            .And.Contains(Abs("/posts/post-1"))
            .And.Contains(Abs("/posts/post-3"))
            .And.Contains(Abs("/posts/cat"))
            .And.Contains(Abs("/tags/"))
            .And.Contains(Abs("/tags/dotnet/"))
            .And.Contains(Abs("/tags/web-api/"))
            .And.Contains(Abs("/categories/"))
            .And.Contains(Abs("/categories/news/"));
        _ = await Assert.That(locs.Count).IsEqualTo(locs.Distinct(StringComparer.Ordinal).Count());
        _ = await Assert.That(locs.Any(l => l.Contains("secret", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.Contains("old-moved", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.Contains("logo", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.Contains("/page/", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.EndsWith(".xml", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Sitemap_OfAnEmptySite_IsValid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync([], ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(FeedsHost.ValidateSitemap(response.Body)).IsEmpty();
    }

    [Test]
    public async Task Sitemap_LastMod_UsesUpdated_ThenDate_ThenNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages =
        [
            new("posts/updated.md", "U", "x", Meta(("updated", "2026-04-01")), StandardSite.Day),
            new("posts/time.md", "T", "x", Meta(("updated", "2026-05-02T08:30:00Z")), StandardSite.Day),
            new("posts/dated.md", "D", "x", null, StandardSite.Day.AddDays(2)),
            new("posts/invalid.md", "I", "x", Meta(("updated", "not a date")), StandardSite.Day.AddDays(3)),
            new("posts/typed.md", "Y", "x", Meta(("updated", new DateTimeOffset(2026, 6, 7, 0, 0, 0, TimeSpan.Zero)))),
            new("pages/plain.md", "P", "x"),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var body = (await host.GetAsync("/sitemap.xml", cancellationToken: ct)).Body;
        var urls = FeedsHost.Urls(body).ToDictionary(FeedsHost.Loc, FeedsHost.LastMod);

        _ = await Assert.That(FeedsHost.ValidateSitemap(body)).IsEmpty();
        _ = await Assert.That(urls[Abs("/posts/updated")]).IsEqualTo("2026-04-01T00:00:00Z");
        _ = await Assert.That(urls[Abs("/posts/time")]).IsEqualTo("2026-05-02T08:30:00Z");
        _ = await Assert.That(urls[Abs("/posts/dated")]).IsEqualTo("2026-03-03T00:00:00Z");
        _ = await Assert.That(urls[Abs("/posts/invalid")]).IsEqualTo("2026-03-04T00:00:00Z");
        _ = await Assert.That(urls[Abs("/posts/typed")]).IsEqualTo("2026-06-07T00:00:00Z");
        _ = await Assert.That(urls[Abs("/plain")]).IsNull();
    }

    [Test]
    public async Task Sitemap_HostileText_NeverLeaksIntoTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string Hostile = "]]> & <script>alert(1)</script> \"q\" 'a' \u0001 \uD800";
        SeedPage[] pages =
        [
            new(
                "posts/h.md",
                Hostile,
                "x",
                Meta(("tags", new List<object?> { Hostile }), ("summary", Hostile)),
                StandardSite.Day
            ),
            new("pages/amp.md", "Amp", "x", Meta(("permalink", "/a&b<c>'d\"e"))),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(FeedsHost.ValidateSitemap(response.Body)).IsEmpty();
        _ = await Assert.That(response.Body).DoesNotContain("<script").And.DoesNotContain("]]>");
        _ = await Assert.That(FeedsHost.Locs(response.Body)).Contains(Abs("/a%26b%3Cc%3E%27d%22e"));
    }

    [Test]
    public async Task Sitemap_IsDeterministic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var first = await FeedsHost.StartAsync(ct: ct);
        await using var second = await FeedsHost.StartAsync(ct: ct);

        var a = (await first.GetAsync("/sitemap.xml", cancellationToken: ct)).Body;
        var b = (await second.GetAsync("/sitemap.xml", cancellationToken: ct)).Body;

        _ = await Assert.That(b).IsEqualTo(a);
    }

    [Test]
    public async Task ReplacedTemplate_ChangesTheOutput(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(
            services: FeedsHost.Replace<NetEvolve.ForgeCMS.Abstractions.Templates.SitemapTemplate, ReplacedSitemap>(),
            ct: ct
        );

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).StartsWith("<replaced-sitemap>").And.EndsWith("</replaced-sitemap>");
    }

    [Test]
    public async Task RealContentAtTheAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SeedPage[] pages = [new("pages/map.md", "Map page", "page body", Meta(("permalink", "/sitemap.xml")))];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("page body");
    }

    [Test]
    public async Task Truncation_KeepsTheFirstAddresses_ReportsADiagnostic_AndLogsAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(services: s => s.AddSingleton(new SitemapLimits(4)), ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);
        var entries = host
            .Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.SitemapTruncated)
            .ToList();

        _ = await Assert.That(FeedsHost.Urls(response.Body).Count).IsEqualTo(4);
        _ = await Assert.That(FeedsHost.ValidateSitemap(response.Body)).IsEmpty();
        _ = await Assert.That(entries.Count).IsEqualTo(1);
        _ = await Assert.That(entries[0].Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entries[0].Arguments.Values["limit"]).IsEqualTo("4");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("sitemap", StringComparison.OrdinalIgnoreCase)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task NoTruncation_AtTheBound_ReportsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Home, /posts/, /about and 5 posts, term pages none: exactly 8 addresses.
        await using var host = await FeedsHost.StartAsync(services: s => s.AddSingleton(new SitemapLimits(8)), ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(FeedsHost.Urls(response.Body).Count).IsEqualTo(8);
        _ = await Assert
            .That(
                host.Services.GetRequiredService<IContentDiagnostics>()
                    .GetEntries()
                    .Any(e => e.Code == ContentDiagnosticCodes.SitemapTruncated)
            )
            .IsFalse();
    }

    [Test]
    public async Task OverlongAddress_IsSkippedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The permalink is valid (up to 2,048 characters), the absolute address with the base is not.
        var permalink = "/" + new string('a', 2040);
        SeedPage[] pages =
        [
            new("pages/long.md", "Long", "x", Meta(("permalink", permalink))),
            new("pages/short.md", "Short", "x"),
        ];
        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(FeedsHost.ValidateSitemap(response.Body)).IsEmpty();
        _ = await Assert.That(FeedsHost.Locs(response.Body)).Contains(Abs("/short"));
        _ = await Assert.That(response.Body).DoesNotContain(new string('a', 100));
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("2048", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    // Without an index file "/" is the automatic overview of the pages collection.
    [Arguments(null, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task Sitemap_ListsTheStartPage_OnlyWhenItAnswers(bool? draft, bool listed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage> { new("pages/about.md", "About", "x") };
        if (draft is { } isDraft)
        {
            pages.Add(new("pages/index.md", "Home", "x", Meta(("draft", isDraft))));
        }

        await using var host = await FeedsHost.StartAsync(pages, ct: ct);

        var home = await host.GetAsync("/", cancellationToken: ct);
        var response = await host.GetAsync("/sitemap.xml", cancellationToken: ct);

        _ = await Assert.That(home.Status).IsEqualTo(listed ? 200 : 404);
        _ = await Assert.That(FeedsHost.Locs(response.Body).Contains(Abs("/"))).IsEqualTo(listed);
    }
}
