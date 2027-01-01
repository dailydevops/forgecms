namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;
using NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>
/// Bodies around and far above SignalR's 32 KB receive limit (issue #640) in a real browser over a real circuit: each is typed
/// into the editor, saved at once and read back unchanged, and no message on the socket reaches the limit.
/// </summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(600_000)]
[ClassDataSource<BrowserFixture>(Shared = SharedType.PerTestSession)]
public class LargeBodyTests(BrowserFixture browser)
{
    private const int ReceiveLimit = 32 * 1024;

    // Quotes, backslashes, umlauts and surrogate pairs grow the JSON and move the part boundaries.
    private const string Line = "Synthetic line \"quoted\" \\ äöü € 😀 of a long article.\n";

    [Test]
    // Just below the size from which body.js sends parts: the whole value travels in Blazor's own "input" event.
    [Arguments("just-below", 160)]
    // About 60 KB.
    [Arguments("large", 1000)]
    public async Task Body_IsEditedAndSavedUnchanged(string name, int lines, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var body = string.Concat(Enumerable.Repeat(Line, lines));
        // Its own site: the test adds a page, which the shared quality content must not see.
        await using var site = new E2ESite("Development", QualityContent.Seed);
        await site.StartAsync(cancellationToken);
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        page.Page.SetDefaultTimeout(120_000); // a loaded machine takes long to fill the editor
        var largestMessage = 0;
        page.Page.WebSocket += (_, socket) =>
            socket.FrameSent += (_, frame) => largestMessage = Math.Max(largestMessage, LargestMessage(frame.Binary));
        _ = await page.GoAsync(new Uri(site.Address, "/cms/content/pages/new"));

        // The prerendered form is not live yet: the slug follows the title only once the circuit answers.
        var slug = page.Page.Locator("#slug");
        while (await slug.InputValueAsync() != name)
        {
            await page.Page.FillAsync("#title", name);
            await Task.Delay(500, cancellationToken);
        }

        var editor = page.Page.Locator("[data-editor-surface] .cm-content");
        await editor.FillAsync(body);
        // Type one more character and save at once: the save must not overtake the text.
        await editor.PressAsync("Control+End");
        await editor.PressAsync("x");
        // Scoped to the editor form: the shell has a submit button of its own (sign out).
        await page.Page.ClickAsync("form:has(#title) button[type=submit]");
        await page.Page.WaitForURLAsync("**/content/pages/edit/**");

        _ = await page.GoAsync(new Uri(page.Page.Url));

        _ = await Assert.That(await page.Page.InputValueAsync("#body")).IsEqualTo(body + "x");
        _ = await Assert.That(largestMessage).IsLessThan(ReceiveLimit);
        _ = await Assert.That(page.ConsoleProblems).IsEmpty();
    }

    // One socket frame can carry several messages of the circuit's binary protocol, each behind its length (7 bits per byte,
    // high bit set while more follow). The receive limit applies to a message, not to the frame.
    private static int LargestMessage(byte[]? frame)
    {
        var largest = 0;
        for (var i = 0; frame is not null && i < frame.Length; )
        {
            var length = 0;
            var shift = 0;
            byte part;
            do
            {
                part = frame[i++];
                length |= (part & 0x7f) << shift;
                shift += 7;
            } while ((part & 0x80) != 0);

            largest = Math.Max(largest, length);
            i += length;
        }

        return largest;
    }
}
