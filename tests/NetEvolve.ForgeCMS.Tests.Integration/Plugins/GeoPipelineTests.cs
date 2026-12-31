namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Geo;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;

/// <summary>The GEO plugin through the real pipeline: <c>/llms.txt</c>, the head link and the <c>/robots.txt</c> groups.</summary>
public class GeoPipelineTests
{
    private static Task<RoutingHost> StartAsync(
        CancellationToken ct,
        Action<GeoOptions>? options = null,
        Action<IServiceCollection>? more = null
    ) => LocalizedSite.StartAsync(ct, services: s =>
        {
            _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure));
            _ = new ForgeCmsBuilder(s).AddGeo(options);
            more?.Invoke(s);
        });

    [Test]
    public async Task LlmsTxt_ListsPublishedItemsGroupedByCollection_WithAbsoluteUrls_AndNoDrafts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.Description = "A synthetic site.");

        var response = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        var body = response.Body;
        _ = await Assert.That(body).StartsWith("# ");
        _ = await Assert.That(body).Contains("\n> A synthetic site.\n");
        _ = await Assert.That(body).Contains("## pages\n").And.Contains("## posts\n");
        _ = await Assert.That(body).Contains("- [About us](https://");
        _ = await Assert.That(body).Contains("/posts/post-1)");
        _ = await Assert.That(body).DoesNotContain("Secret").And.DoesNotContain("Beitrag");
        _ = await Assert
            .That(body.IndexOf("## pages", StringComparison.Ordinal))
            .IsLessThan(body.IndexOf("## posts", StringComparison.Ordinal));
    }

    [Test]
    public async Task LlmsTxt_IsBoundedByMaxItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.MaxItems = 2);

        var response = await host.GetAsync("/llms.txt", cancellationToken: ct);

        var links = response.Body.Split('\n').Count(l => l.StartsWith("- [", StringComparison.Ordinal));
        _ = await Assert.That(links).IsEqualTo(2);
    }

    [Test]
    public async Task LlmsTxt_IsDeterministic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var first = await host.GetAsync("/llms.txt", cancellationToken: ct);
        var second = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
    }

    [Test]
    public async Task ReplaceTemplate_ChangesTheLlmsTxt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, more: s =>
            _ = s.Configure<ForgeTemplateOptions>(o =>
                o.Registrations.Add(r => r.Use<LlmsTemplate, ReplacedLlmsTemplate>())
            )
        );

        var response = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body).IsEqualTo("replaced");
    }

    [Test]
    public async Task HeadLink_PointsToLlmsTxt_OnAPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("rel=\"alternate\" type=\"text/plain\" href=\"https://");
        _ = await Assert.That(response.Body).Contains("/llms.txt\"");
    }

    [Test]
    public async Task HeadLink_CanBeSwitchedOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.HeadLink = false);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("llms.txt");
    }

    [Test]
    public async Task RobotsTxt_AllowsKnownAiCrawlers_AndDisallowsNamedOnes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.DisallowedCrawlers.Add("GPTBot"));

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("User-agent: GPTBot\nDisallow: /\n");
        _ = await Assert.That(response.Body).Contains("User-agent: ClaudeBot\nAllow: /\n");
        _ = await Assert.That(response.Body).DoesNotContain("User-agent: GPTBot\nAllow");
    }

    [Test]
    public async Task RobotsTxt_WithRobotsOff_HasNoAiGroups(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.Robots = false);

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("ClaudeBot");
    }

    [Test]
    public async Task Export_WritesLlmsTxt_AndSkipsItWhenContentHoldsTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var plain = await ExportHost.StartStandardAsync(
            configureServices: (s, p) => _ = new ForgeCmsBuilder(s).AddGeo(),
            cancellationToken: ct
        );
        await using var hidden = await ExportHost.StartStandardAsync(
            pages:
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/llms.md", "Llms", "page body", StandardSite.Meta(("permalink", "/llms.txt"))),
            ],
            configureServices: (s, p) => _ = new ForgeCmsBuilder(s).AddGeo(),
            cancellationToken: ct
        );

        var included = await plain.ExportAsync(cancellationToken: ct);
        var skipped = await hidden.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(included.Failed).IsEmpty();
        _ = await Assert.That(included.Exported).Contains("/llms.txt");
        _ = await Assert.That(await File.ReadAllTextAsync(Path.Combine(plain.Output, "llms.txt"), ct)).StartsWith("# ");
        _ = await Assert.That(skipped.Skipped).Contains("/llms.txt");
    }
}
