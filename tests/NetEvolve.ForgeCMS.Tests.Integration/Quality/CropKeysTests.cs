namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>
/// The admin's <c>crop.js</c> in a real browser: arrow keys on the crop area do not scroll the page, everything else keeps its
/// default. A synthetic tall page stands in for the crop editor, because the script only looks at the id of the focused element.
/// </summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(60_000)]
[ClassDataSource<BrowserFixture>(Shared = SharedType.PerTestSession)]
public class CropKeysTests(BrowserFixture browser)
{
    private const string Markup =
        "<div id=\"crop-frame\" tabindex=\"0\">crop</div><button id=\"next\">next</button><div style=\"height:3000px\"></div>";

    [Test]
    public async Task ArrowKeys_OnTheCropArea_DoNotScrollThePage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await OpenAsync();
        await page.Page.FocusAsync("#crop-frame");

        var prevented = new List<bool>();
        foreach (var key in new[] { "ArrowDown", "ArrowUp", "ArrowLeft", "ArrowRight", "Shift+ArrowDown" })
        {
            await page.Page.Keyboard.PressAsync(key);
            prevented.Add(await page.Page.EvaluateAsync<bool>("() => window.lastPrevented"));
        }

        await page.Page.Keyboard.PressAsync("Alt+ArrowLeft");
        var altPrevented = await page.Page.EvaluateAsync<bool>("() => window.lastPrevented");
        await page.Page.Keyboard.PressAsync("Tab");

        using (Assert.Multiple())
        {
            _ = await Assert.That(prevented).DoesNotContain(false);
            _ = await Assert.That(await page.Page.EvaluateAsync<int>("() => window.scrollY")).IsEqualTo(0);
            _ = await Assert.That(altPrevented).IsFalse();
            _ = await Assert
                .That(await page.Page.EvaluateAsync<string>("() => document.activeElement.id"))
                .IsEqualTo("next");
        }
    }

    [Test]
    public async Task ArrowKeys_OutsideTheCropArea_StillScrollThePage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await OpenAsync();

        await page.Page.Keyboard.PressAsync("ArrowDown");

        _ = await page.Page.WaitForFunctionAsync("() => window.scrollY > 0");
        _ = await Assert.That(await page.Page.EvaluateAsync<bool>("() => window.lastPrevented")).IsFalse();
    }

    // Autofill and datalist picks dispatch "keydown" events without a key; the script is loaded on every admin page.
    [Test]
    public async Task KeydownWithoutAKey_OutsideTheCropArea_DoesNotThrow(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await OpenAsync();

        _ = await page.Page.EvaluateAsync("() => document.body.dispatchEvent(new Event('keydown', { bubbles: true }))");

        _ = await Assert.That(page.ConsoleProblems).IsEmpty();
    }

    private async Task<QualityPage> OpenAsync()
    {
        var page = await QualityPage.OpenAsync(browser, "light", 800, 600);
        await page.Page.SetContentAsync(Markup);
        _ = await page.Page.AddScriptTagAsync(
            new PageAddScriptTagOptions
            {
                Path = Path.Combine(QualityRepo.Root, "src", "NetEvolve.ForgeCMS.Admin", "wwwroot", "crop.js"),
            }
        );
        // Registered after crop.js, so it sees what that listener decided.
        _ = await page.Page.EvaluateAsync(
            "() => document.addEventListener('keydown', e => window.lastPrevented = e.defaultPrevented)"
        );
        return page;
    }
}
