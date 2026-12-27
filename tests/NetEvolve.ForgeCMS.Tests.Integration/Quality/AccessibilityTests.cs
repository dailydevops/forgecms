namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;

/// <summary>axe-core on the default theme and the admin: WCAG 2.0 to 2.2 A and AA, zero violations, no allow-list, best-practice rules off.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(120_000)]
[ClassDataSource<BrowserFixture, QualitySite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class AccessibilityTests(BrowserFixture browser, QualitySite site)
{
    private static readonly AxeRunOptions Options = new()
    {
        RunOnly = new RunOnlyOptions { Type = "tag", Values = [.. AxeEvaluator.Tags] },
    };

    // The admin editor embeds the preview in a sandboxed srcdoc frame without scripts. axe cannot talk to such a frame and waits
    // for it without an end (verified: no result after 150 s), so the admin run leaves frames out; the markup the preview shows is
    // the public page content, which the public matrix checks.
    private static readonly AxeRunOptions AdminOptions = new() { RunOnly = Options.RunOnly, Iframes = false };

    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Public))]
    public Task PublicPage_HasNoAxeViolations(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        CancellationToken cancellationToken
    ) => AssertCleanAsync(name, path, scheme, width, height, Options, cancellationToken);

    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Admin))]
    public Task AdminPage_HasNoAxeViolations(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        CancellationToken cancellationToken
    ) => AssertCleanAsync(name, path, scheme, width, height, AdminOptions, cancellationToken);

    private async Task AssertCleanAsync(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        AxeRunOptions options,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, scheme, width, height);
        _ = await page.GoAsync(new Uri(site.Address, path));

        var result = await page.Page.RunAxe(options);

        var violations = AxeEvaluator.Evaluate($"{name} {path} ({scheme}, {width}x{height})", result);
        _ = await Assert.That(violations).IsEmpty();
    }
}
