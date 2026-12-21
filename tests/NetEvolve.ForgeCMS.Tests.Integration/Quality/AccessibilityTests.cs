namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;

/// <summary>axe-core on the default theme and the admin: WCAG 2.0 to 2.2 A and AA, zero violations, no allow-list, best-practice rules off.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[ClassDataSource<BrowserFixture, QualitySite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class AccessibilityTests(BrowserFixture browser, QualitySite site)
{
    private static readonly AxeRunOptions Options = new()
    {
        RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. AxeEvaluator.Tags] },
    };

    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Public))]
    public Task PublicPage_HasNoAxeViolations(string name, string path, string scheme, int width, int height) =>
        AssertCleanAsync(name, path, scheme, width, height);

    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Admin))]
    public Task AdminPage_HasNoAxeViolations(string name, string path, string scheme, int width, int height) =>
        AssertCleanAsync(name, path, scheme, width, height);

    private async Task AssertCleanAsync(string name, string path, string scheme, int width, int height)
    {
        await using var page = await QualityPage.OpenAsync(browser, scheme, width, height);
        _ = await page.GoAsync(new Uri(site.Address, path));

        var result = await page.Page.RunAxe(Options);

        var violations = AxeEvaluator.Evaluate($"{name} {path} ({scheme}, {width}x{height})", result);
        _ = await Assert.That(violations).IsEmpty();
    }
}
