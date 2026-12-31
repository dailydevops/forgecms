namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>
/// The Mermaid and Kroki diagram plugins in Chromium on the sample's <c>/docs/diagrams/</c> page under the default Content-Security-Policy
/// (no <c>BypassCSP</c>). Kroki runs as the <c>kroki</c> container of the AppHost (<c>ASPIRE_CONTAINER_RUNTIME=podman</c> works).
/// </summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(300_000)]
[ClassDataSource<BrowserFixture, DiagramSite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class DiagramTests(BrowserFixture browser, DiagramSite site)
{
    private const string Path = "/docs/diagrams/";

    // Under style-src 'self' the browser reports every inline style attribute it blocks. The Kroki SVG (PlantUML) carries them; the
    // blocked attributes only drop decoration, the diagram keeps its geometry (point 1 of issue #510).
    private const string InlineStyleCspError = "Applying inline style violates";

    [Test]
    public async Task Mermaid_RendersAnSvg_AndTheConsoleHoldsOnlyTheKrokiStyleErrors(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The page holds the Kroki diagram too, and a failed Kroki request is cached with the fragment: wait for Kroki first.
        await site.WaitForKrokiAsync(cancellationToken);
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        var response = await page.GoAsync(new Uri(site.Address, Path));
        _ = await Assert.That(response.Status).IsEqualTo(200);

        try
        {
            _ = await page.Page.WaitForSelectorAsync(
                "div.forge-mermaid svg",
                new PageWaitForSelectorOptions { Timeout = 30_000 }
            );
        }
        catch (TimeoutException exception)
        {
            var body = await page.Page.Locator("main").InnerHTMLAsync();
            throw new InvalidOperationException(
                $"No Mermaid SVG. Console: {string.Join(" | ", page.ConsoleProblems)}. Main: {body}",
                exception
            );
        }
        _ = await page.SettledContentAsync(cancellationToken);

        _ = await Assert.That(await page.Page.Locator("div.forge-mermaid svg").CountAsync()).IsEqualTo(1);
        _ = await Assert.That(await page.Page.Locator("pre.mermaid").IsHiddenAsync()).IsTrue();
        // Mermaid itself causes none: its inline styles move into the CSSOM, so only the Kroki SVG reports (one per style attribute).
        var unknown = page.ConsoleProblems.Where(p => !IsInlineStyleCspError(p)).ToList();
        _ = await Assert.That(unknown).IsEmpty();
        var styled = await page
            .Page.Locator("div.forge-diagram svg [style], div.forge-diagram svg[style]")
            .CountAsync();
        _ = await Assert.That(page.ConsoleProblems.Count).IsEqualTo(styled);
    }

    [Test]
    public async Task Kroki_RendersAnInlineSvg(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await site.WaitForKrokiAsync(cancellationToken);
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        var response = await page.GoAsync(new Uri(site.Address, Path));
        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await page.SettledContentAsync(cancellationToken);

        var diagram = page.Page.Locator("div.forge-diagram[data-diagram=plantuml] svg");
        _ = await Assert.That(await diagram.CountAsync()).IsEqualTo(1);
        _ = await Assert.That(await page.Page.Locator("pre code.language-plantuml").CountAsync()).IsEqualTo(0);
    }

    internal static bool IsInlineStyleCspError(string problem) =>
        problem.StartsWith("error:", StringComparison.Ordinal)
        && problem.Contains(InlineStyleCspError, StringComparison.Ordinal);
}
