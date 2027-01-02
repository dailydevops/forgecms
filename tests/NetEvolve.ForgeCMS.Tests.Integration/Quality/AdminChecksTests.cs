namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.AspNetCore.Builder;
using Microsoft.Playwright;
using NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

/// <summary>The admin under the full default Content-Security-Policy (from issue #236): it loads, keeps its circuit, previews and reconnects.</summary>
[Category("Quality")]
[SkipUnlessQualityRun]
[Timeout(120_000)]
[ClassDataSource<BrowserFixture, QualitySite>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public class AdminChecksTests(BrowserFixture browser, QualitySite site)
{
    private const string DefaultPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private const string LongPollingFallbackWarning =
        "Failed to connect via WebSockets, using the Long Polling fallback transport.";

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ReconnectWait = TimeSpan.FromSeconds(90);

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
        _ = await page.GoAsync(new Uri(site.Address, "/cms/"), WaitUntilState.Load);
        var request = await poll;

        _ = await Assert.That(request.Url).Contains("/_blazor?id=");
        // The test removes WebSocket on purpose, so SignalR logs this one warning when it falls back; whether it arrives before
        // or after the first poll request is a race. Every other console problem still fails the test.
        string[] problems;
        lock (page.ConsoleProblems)
        {
            problems =
            [
                .. page.ConsoleProblems.Where(p => !p.Contains(LongPollingFallbackWarning, StringComparison.Ordinal)),
            ];
        }

        _ = await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task Preview_ShowsTextAndImages(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        // Diagnosis only: the console message of a failed request carries no URL, so the failing responses are collected from the start.
        var failed = new List<string>();
        page.Page.Response += (_, response) =>
        {
            if (response.Status >= 400)
            {
                lock (failed)
                {
                    failed.Add($"{response.Status} {response.Url} from frame {response.Request.Frame.Url}");
                }
            }
        };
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

        var srcdoc = await page.Page.Locator("iframe[title='Preview']").GetAttributeAsync("srcdoc") ?? "(none)";
        _ = await Assert
            .That(page.ConsoleProblems)
            .IsEmpty()
            .Because(
                $"failing responses: [{string.Join("; ", failed)}]; preview srcdoc starts with: {srcdoc[..Math.Min(srcdoc.Length, 160)]}"
            );
    }

    [Test]
    [Timeout(150_000)]
    public async Task ReconnectDisplay_AppearsStyledWhenTheConnectionDrops(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var page = await QualityPage.OpenAsync(browser, "light", 1280, 800);
        var socket = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Page.WebSocket += (_, ws) => socket.TrySetResult(ws.Url);
        _ = await page.GoAsync(new Uri(site.Address, "/cms/"));
        _ = await socket.Task.WaitAsync(Wait, cancellationToken);

        // The drop is a lost network, not a closed socket: a WebSocketRoute can only close cleanly (wasClean = true), which
        // Blazor answers by showing the display for a moment and hiding it again. Offline, the open connection breaks and every
        // retry fails, so the display stays up. SignalR notices a silent connection only after its 30 s server timeout.
        await page.Context.SetOfflineAsync(true);

        var modal = page.Page.Locator("#components-reconnect-modal");
        await Assertions.Expect(modal).ToBeVisibleAsync(Visible(ReconnectWait));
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

    private static LocatorAssertionsToBeVisibleOptions Visible(TimeSpan? wait = null) =>
        new() { Timeout = (float)(wait ?? Wait).TotalMilliseconds };
}
