namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class RobotsDocumentTests
{
    private const string SitemapLine = "Sitemap: " + RobotsHost.Base + "/sitemap.xml\n";

    [Test]
    public async Task WithoutPlugins_AnswersTheSitemapLineOnly_WithTheFixedHeaders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(ct: ct);

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEqualTo(SitemapLine);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Header("Cache-Control")).StartsWith("public, max-age=");
        _ = await Assert.That(response.Header("ETag")).StartsWith("\"");
        _ = await Assert.That(response.Header("X-Robots-Tag")).IsNullOrEmpty();
    }

    [Test]
    public async Task PluginRules_AreMerged_ByPluginName_ThenRegistrationOrder_MatchesSnapshot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Registered in the opposite order of their names: the output follows the names.
        await using var host = await RobotsHost.StartAsync(
            plugins: b => b.AddForgeCmsPlugin<ZetaRobotsPlugin>().AddForgeCmsPlugin<AlphaRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Verify(response.Body, "txt");
    }

    [Test]
    public async Task Output_IsLfOnly_AndUtf8WithoutBom(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            plugins: b => b.AddForgeCmsPlugin<AlphaRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("\r");
        _ = await Assert.That(response.Body.Length > 0 && response.Body[0] == '\uFEFF').IsFalse();
        _ = await Assert.That(response.Body).EndsWith("\n");
    }

    [Test]
    public async Task HostileInput_IsDropped_Reported_AndNeverReachesTheOutput(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            plugins: b => b.AddForgeCmsPlugin<HostileRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);
        var entries = RobotsHost.Entries(host, ContentDiagnosticCodes.RobotsRuleInvalid);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var lines = response.Body.Split('\n');
        _ = await Assert.That(lines.Count(l => l.StartsWith("User-agent:", StringComparison.Ordinal))).IsEqualTo(1);
        _ = await Assert.That(lines).Contains("User-agent: hostile-bot");
        _ = await Assert.That(lines.Count(l => l.StartsWith("Disallow:", StringComparison.Ordinal))).IsEqualTo(4);
        _ = await Assert
            .That(lines)
            .Contains("Disallow: *")
            .And.Contains("Allow: /ok")
            .And.Contains("Disallow: /*.pdf$")
            // Printable ASCII is written as it is: a text document is not HTML.
            .And.Contains("Disallow: /q?a=1&b=<2>");
        _ = await Assert.That(response.Body).DoesNotContain("\0");
        _ = await Assert.That(response.Body).DoesNotContain("#");
        _ = await Assert.That(response.Body).DoesNotContain("bad agent");
        _ = await Assert.That(response.Body).DoesNotContain("\u00e9");
        _ = await Assert.That(lines.Where(l => l.Length > 0 && !l.Contains(':', StringComparison.Ordinal))).IsEmpty();

        // 15 invalid entries, one diagnostic per plugin and reason (the collector keeps identical entries once).
        _ = await Assert.That(entries.Count).IsEqualTo(3);
        _ = await Assert.That(entries.All(e => e.Severity == ContentDiagnosticSeverity.Warning)).IsTrue();
        _ = await Assert.That(entries.All(e => e.Arguments.Values["plugin"] == "hostile")).IsTrue();
        _ = await Assert
            .That(entries.Select(e => e.Arguments.Values["reason"]).Distinct().Order())
            .IsEquivalentTo(["robotsAgent", "robotsKind", "robotsPath"]);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("hostile", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task MoreThan50RulesInAGroup_AreCut_AndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            plugins: b => b.AddForgeCmsPlugin<ManyRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);
        var entries = RobotsHost.Entries(host, ContentDiagnosticCodes.RobotsRulesTruncated);

        _ = await Assert
            .That(response.Body.Split('\n').Count(l => l.StartsWith("Disallow:", StringComparison.Ordinal)))
            .IsEqualTo(50);
        _ = await Assert.That(response.Body).Contains("Disallow: /p49\n").And.DoesNotContain("/p50");
        _ = await Assert.That(entries.Single().Arguments.Values["limit"]).IsEqualTo("50");
    }

    [Test]
    public async Task MoreThan100RulesInTotal_AreCut_AndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            plugins: b =>
                b.AddForgeCmsPlugin<TotalARobotsPlugin>()
                    .AddForgeCmsPlugin<TotalBRobotsPlugin>()
                    .AddForgeCmsPlugin<TotalCRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);
        var entries = RobotsHost.Entries(host, ContentDiagnosticCodes.RobotsRulesTruncated);

        _ = await Assert
            .That(response.Body.Split('\n').Count(l => l.StartsWith("Disallow:", StringComparison.Ordinal)))
            .IsEqualTo(100);
        _ = await Assert.That(response.Body).DoesNotContain("User-agent: c");
        _ = await Assert.That(entries.Single().Arguments.Values["limit"]).IsEqualTo("100");
    }

    [Test]
    public async Task MoreThan20Groups_AreCut_AndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            plugins: b => b.AddForgeCmsPlugin<GroupsRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);
        var entries = RobotsHost.Entries(host, ContentDiagnosticCodes.RobotsRulesTruncated);

        _ = await Assert
            .That(response.Body.Split('\n').Count(l => l.StartsWith("User-agent:", StringComparison.Ordinal)))
            .IsEqualTo(20);
        _ = await Assert.That(response.Body).Contains("User-agent: bot20\n").And.DoesNotContain("bot21");
        _ = await Assert.That(entries.Single().Arguments.Values["limit"]).IsEqualTo("20");
    }

    [Test]
    public async Task Disabled_HasNoDocument_AndReadsNoPluginRules(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            options: o => o.Robots.Enabled = false,
            plugins: b => b.AddForgeCmsPlugin<HostileRobotsPlugin>(),
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(RobotsHost.Entries(host, ContentDiagnosticCodes.RobotsRuleInvalid)).IsEmpty();
    }

    [Test]
    public async Task PublishedContent_AtTheAddress_Wins_AndTheDocumentIsReportedAsShadowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            [new SeedPage("pages/robots.md", "Robots", "page body", StandardSite.Meta(("permalink", "/robots.txt")))],
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);
        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);
        var entries = RobotsHost.Entries(host, ContentDiagnosticCodes.DocumentShadowed);

        _ = await Assert.That(response.Header("Content-Type")).StartsWith("text/html");
        _ = await Assert.That(response.Body).Contains("page body");
        _ = await Assert.That(entries.Single().Arguments.Values["address"]).IsEqualTo("/robots.txt");
    }

    [Test]
    public async Task ADraft_AtTheAddress_DoesNotHideTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(
            [
                new SeedPage(
                    "pages/robots.md",
                    "Robots",
                    "page body",
                    StandardSite.Meta(("permalink", "/robots.txt"), ("draft", true))
                ),
            ],
            ct: ct
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEqualTo(SitemapLine);
    }

    [Test]
    public async Task MultilingualHost_ServesOneFile_ForTheHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            LocalizedSite.Pages(),
            languages: LocalizedSite.Languages,
            cancellationToken: ct
        );

        var root = await host.GetAsync("/robots.txt", cancellationToken: ct);
        var german = await host.GetAsync("/de/robots.txt", cancellationToken: ct);

        _ = await Assert.That(root.Status).IsEqualTo(200);
        _ = await Assert
            .That(root.Body.Split('\n').Count(l => l.StartsWith("Sitemap:", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert.That(german.Status).IsEqualTo(404);
    }

    private static SiteConfiguration SiteAt(string baseUrl) =>
        new("Synthetic Site", new Uri(baseUrl), StandardSite.Collections(), null, "en-US");

    [Test]
    public async Task SitemapLine_IsBuiltFromTheConfiguredBaseAddress_AndKeepsABasePath(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(ct: ct);
        ((FixedConfiguration)host.Parts.Configuration).Current = SiteAt("https://example.test/blog/");

        // The request names another host; it must not leak into the document.
        var response = await host.GetAsync("/robots.txt", headers: h => h.Host = "evil.example", cancellationToken: ct);

        _ = await Assert.That(response.Body).IsEqualTo("Sitemap: https://example.test/blog/sitemap.xml\n");
    }

    [Test]
    public async Task SitemapLine_IsLeftOut_WhenTheAddressIsLongerThanTheSitemapAllows(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RobotsHost.StartAsync(ct: ct);
        ((FixedConfiguration)host.Parts.Configuration).Current = SiteAt(
            "https://example.test/" + new string('a', 2100) + "/"
        );

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEmpty();
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("robots", StringComparison.OrdinalIgnoreCase)
                )
            )
            .IsTrue();
    }
}
