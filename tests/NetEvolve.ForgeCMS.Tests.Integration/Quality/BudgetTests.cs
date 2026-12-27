namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>Page weight (60 KB without images) and JavaScript (15 KB without highlight.js and mermaid.js) on the sample site, as transferred bytes.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(120_000)]
[ClassDataSource<BrowserFixture, SampleSite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class BudgetTests(BrowserFixture browser, SampleSite site)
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

        var violations = PageWeightChecker.Check(path, await page.TransfersAsync());

        _ = await Assert.That(violations).IsEmpty();
    }
}
