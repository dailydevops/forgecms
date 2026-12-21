namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Playwright;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The admin under the full default Content-Security-Policy (from issue #236): it loads, keeps its circuit, previews and reconnects.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[ClassDataSource<BrowserFixture, QualitySite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public partial class AdminChecksTests(BrowserFixture browser, QualitySite site)
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    [GeneratedRegex("/_blazor")]
    private static partial Regex BlazorEndpoint();

    [Test]
    public async Task Admin_LoadsAndAttachesToTheCircuitUnderTheDefaultPolicy(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        var socket = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Page.WebSocket += (_, ws) => socket.TrySetResult(ws.Url);

        var response = await page.GoAsync(new Uri(site.Address, "/cms/"));

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Headers["content-security-policy"]).IsEqualTo(DefaultPolicy);
        _ = await Assert.That(await socket.Task.WaitAsync(Wait, cancellationToken)).Contains("/_blazor");
        _ = await Assert.That(page.ConsoleProblems).IsEmpty();
    }

    [Test]
    public async Task Admin_AttachesThroughLongPollingWhenWebSocketsAreUnavailable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800, context =>
            context.AddInitScriptAsync("Object.defineProperty(window, 'WebSocket', { value: undefined });")
        );
        var poll = page.Page.WaitForRequestAsync(
            request => request.Url.Contains("/_blazor?id=", StringComparison.Ordinal),
            new PageWaitForRequestOptions { Timeout = (float)Wait.TotalMilliseconds }
        );

        // No network-idle wait: a long poll is always open.
        _ = await page.Page.GotoAsync(new Uri(site.Address, "/cms/").ToString());
        var request = await poll;

        _ = await Assert.That(request.Url).Contains("/_blazor?id=");
        _ = await Assert.That(page.ConsoleProblems).IsEmpty();
    }

    [Test]
    public async Task Preview_ShowsTextAndImages(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        _ = await page.GoAsync(new Uri(site.Address, "/cms/content/pages/edit/pages/gallery/index.md"));

        var frame = page.Page.FrameLocator("iframe[title='Preview']");
        await Assertions.Expect(frame.GetByText("Preview text marker.")).ToBeVisibleAsync(Visible());
        foreach (var alt in new[] { "Site logo", "Local photo" })
        {
            var image = frame.GetByAltText(alt);
            await Assertions.Expect(image).ToBeVisibleAsync(Visible());
            _ = await Assert
                .That(await image.EvaluateAsync<bool>("i => i.complete && i.naturalWidth > 0"))
                .IsTrue()
                .Because($"the preview image '{alt}' must load");
        }

        _ = await Assert.That(page.ConsoleProblems).IsEmpty();
    }

    [Test]
    public async Task ReconnectDisplay_AppearsStyledWhenTheConnectionDrops(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        var first = new TaskCompletionSource<IWebSocketRoute>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dropped = false;
        // The first connection is passed through; once the test drops it, every retry is closed at once, so the display stays up.
        await page.Page.RouteWebSocketAsync(BlazorEndpoint(), route =>
        {
            if (Volatile.Read(ref dropped))
            {
                _ = route.CloseAsync();
                return;
            }

            _ = route.ConnectToServer();
            _ = first.TrySetResult(route);
        });
        _ = await page.GoAsync(new Uri(site.Address, "/cms/"));
        var connection = await first.Task.WaitAsync(Wait, cancellationToken);

        Volatile.Write(ref dropped, true);
        await connection.CloseAsync();

        var modal = page.Page.Locator("#components-reconnect-modal");
        await Assertions.Expect(modal).ToBeVisibleAsync(Visible());
        var box = modal.Locator(".reconnect-box");
        await Assertions.Expect(box).ToBeVisibleAsync(Visible());
        // Styled: the full-screen overlay and the white box of admin.css, not an unstyled inline element.
        _ = await Assert
            .That(await modal.EvaluateAsync<string>("e => getComputedStyle(e).position"))
            .IsEqualTo("fixed");
        _ = await Assert
            .That(await box.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor"))
            .IsEqualTo("rgb(255, 255, 255)");
    }

    [Test]
    public async Task HostWithoutSecurityHeaders_SendsFrameAncestorsNoneOnAdminPages(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var app = await AdminHost.StartAsync(AdminHost.RequireAdminRole, "/cms", cancellationToken);
        using var client = AdminHost.ClientFor(app, AdminHost.RequiredRole);

        using var response = await client.GetAsync(new Uri("/cms", UriKind.Relative), cancellationToken);

        _ = await Assert.That(response.Headers.GetValues("Content-Security-Policy")).HasSingleItem();
        _ = await Assert
            .That(response.Headers.GetValues("Content-Security-Policy").Single())
            .IsEqualTo("frame-ancestors 'none'");
    }

    private static LocatorAssertionsToBeVisibleOptions Visible() => new() { Timeout = (float)Wait.TotalMilliseconds };
}
