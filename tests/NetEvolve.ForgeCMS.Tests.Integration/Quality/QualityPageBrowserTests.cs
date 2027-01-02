namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>The DOM settle wait of <see cref="QualityPage"/> against a real browser (issue #571).</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(60_000)]
[ClassDataSource<BrowserFixture>(Shared = SharedType.PerTestSession)]
public class QualityPageBrowserTests(BrowserFixture browser)
{
    // Playwright cannot abort a request with net::ERR_NETWORK_CHANGED, so the page logs what Chromium would log.
    [Test]
    [Arguments(1, 0)]
    [Arguments(2, 1)]
    public async Task GoAsync_ReloadsOnceForAResourceThatFailedOnANetworkChange(
        int failingLoads,
        int expectedProblems,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 390, 844);
        var loads = 0;
        _ = await page.Page.RouteAsync("http://quality.invalid/", route =>
        {
            var script =
                ++loads <= failingLoads
                    ? "<script>console.error('Failed to load resource: net::ERR_NETWORK_CHANGED')</script>"
                    : "";
            return route.FulfillAsync(
                new RouteFulfillOptions
                {
                    ContentType = "text/html",
                    Body = "<!DOCTYPE html><link rel=\"icon\" href=\"data:,\"><p>x</p>" + script,
                }
            );
        });

        _ = await page.GoAsync(new Uri("http://quality.invalid/"));

        _ = await Assert.That(loads).IsEqualTo(2);
        _ = await Assert.That(page.ConsoleProblems.Count).IsEqualTo(expectedProblems);
        _ = await Assert.That((await page.TransfersAsync()).Count).IsEqualTo(1);
    }

    [Test]
    public async Task SettledContent_WaitsUntilTheHeadHoldsExactlyOneTitle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 390, 844);
        // The admin's prerendered state: the static title and, behind a Blazor marker, the one of HeadOutlet. The static one
        // goes only when the circuit has taken over, here after 1.5 s, which is longer than the 250 ms stability interval.
        await page.Page.SetContentAsync(
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title id=\"static\">Static</title>"
                + "<!--bl-root--><title>Page</title><!--/bl-root--></head><body><p>x</p>"
                + "<script>setTimeout(() => document.getElementById('static').remove(), 1500);</script></body></html>"
        );

        var html = await page.SettledContentAsync(cancellationToken);

        _ = await Assert.That(html.Split("<title", StringSplitOptions.None).Length - 1).IsEqualTo(1);
    }
}
