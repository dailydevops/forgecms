namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The DOM settle wait of <see cref="QualityPage"/> against a real browser (issue #571).</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(60_000)]
[ClassDataSource<BrowserFixture>(Shared = SharedType.PerTestSession)]
public class QualityPageBrowserTests(BrowserFixture browser)
{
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
