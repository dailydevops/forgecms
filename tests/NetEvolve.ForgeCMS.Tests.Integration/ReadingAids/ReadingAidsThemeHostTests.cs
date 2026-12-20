namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;

public class ReadingAidsThemeHostTests
{
    [Test]
    public async Task PostPage_WithTheDefaultTheme_RendersAllFiveAidsInLayoutOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            ReadingAidsHost.Posts(),
            null,
            s => _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure)),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/posts/alpha", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var html = response.Body;
        var markers = new[]
        {
            "<h1>Alpha</h1>",
            "forge-reading-time",
            "class=\"forge-series\"",
            "class=\"forge-toc\"",
            "class=\"forge-content\"",
            "class=\"forge-post-nav\"",
            "class=\"forge-related\"",
        };
        var positions = markers.Select(m => html.IndexOf(m, StringComparison.Ordinal)).ToList();
        _ = await Assert.That(positions).DoesNotContain(-1);
        _ = await Assert.That(positions).IsEquivalentTo(positions.Order().ToList());
        _ = await Assert.That(html).Contains("href=\"#first-topic\"").And.Contains("aria-current=\"page\"");
        _ = await Assert.That(html).DoesNotContain("style=");
    }

    [Test]
    public async Task PostPage_WithTheDefaultTheme_WithoutAids_RendersNoAidMarkup(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new[] { ReadingAidsHost.Post("lonely", "Lonely", 1, "Just text.") };
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages,
            null,
            s => _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure)),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/posts/lonely", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .DoesNotContain("forge-toc")
            .And.DoesNotContain("forge-series")
            .And.DoesNotContain("forge-related")
            .And.DoesNotContain("forge-post-nav");
    }
}
