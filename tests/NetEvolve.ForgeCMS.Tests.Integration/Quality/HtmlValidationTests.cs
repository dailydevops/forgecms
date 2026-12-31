namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The Nu HTML Checker on the rendered pages: errors fail, warnings are reported in the test output.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(360_000)]
[ClassDataSource<BrowserFixture, QualitySite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class HtmlValidationTests(BrowserFixture browser, QualitySite site)
{
    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Public))]
    public Task PublicPage_IsValidHtml(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        CancellationToken cancellationToken
    ) => AssertValidAsync(name, path, scheme, width, height, cancellationToken);

    [Test]
    [MethodDataSource(typeof(QualityMatrix), nameof(QualityMatrix.Admin))]
    public Task AdminPage_IsValidHtml(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        CancellationToken cancellationToken
    ) => AssertValidAsync(name, path, scheme, width, height, cancellationToken, stripBlazorAttributes: true);

    private async Task AssertValidAsync(
        string name,
        string path,
        string scheme,
        int width,
        int height,
        CancellationToken cancellationToken,
        bool stripBlazorAttributes = false
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var checker = await site.StartHtmlCheckerAsync(cancellationToken);
        await using var page = await QualityPage.OpenAsync(browser, scheme, width, height);
        _ = await page.GoAsync(new Uri(site.Address, path));
        var html = await page.SettledContentAsync();
        if (stripBlazorAttributes)
        {
            // Blazor marks elements with event handlers with _bl_<guid> in the DOM; the checker rejects them.
            html = HtmlChecker.StripBlazorAttributes(html);
        }

        using var client = new HttpClient();
        var result = await HtmlChecker.CheckAsync(client, checker, html, cancellationToken);

        var label = $"{name} {path} ({scheme}, {width}x{height})";
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"HTML warning {label}: {warning}");
        }

        _ = await Assert.That(result.Errors).IsEmpty().Because(label);
    }
}
