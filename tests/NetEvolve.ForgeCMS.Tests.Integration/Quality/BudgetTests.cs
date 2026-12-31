namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>Page weight (60 KB without images) and JavaScript (15 KB without highlight.js and mermaid.js) on the sample site, as transferred bytes. The host serves the static web assets (<c>/_content/</c>, the theme included), so the theme counts.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(120_000)]
[ClassDataSource<BrowserFixture, DiagramSite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class BudgetTests(BrowserFixture browser, DiagramSite site)
{
    public static IEnumerable<string> Pages() => ["/", "/about/", "/docs/", "/docs/configuration/", "/posts/"];

    [Test]
    [MethodDataSource(nameof(Pages))]
    public async Task Page_StaysWithinTheBudgets(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Mobile profile; the cache is empty because every page gets its own context.
        await using var page = await QualityPage.OpenAsync(browser, "light", 390, 844);
        var response = await page.GoAsync(new Uri(site.Address, path));
        _ = await Assert.That(response.Status).IsEqualTo(200);

        var transfers = await page.TransfersAsync();
        // Without static web assets every /_content/ asset is a 404 and the budgets would not measure the theme (issue #574).
        _ = await Assert
            .That(transfers.Any(static t => t.Url.Contains("/_content/", StringComparison.Ordinal) && t.Status == 200))
            .IsTrue();

        var violations = PageWeightChecker.Check(path, transfers);

        _ = await Assert.That(violations).IsEmpty();
    }
}
