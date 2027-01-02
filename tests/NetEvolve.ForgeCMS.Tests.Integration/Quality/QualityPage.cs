namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>A page in its own browser context (no cache, so every load is a cold load) and the helpers the quality tests share.</summary>
internal sealed class QualityPage : IAsyncDisposable
{
    private readonly IBrowserContext _context;
    private readonly List<Task<TransferredResource>> _transfers = [];

    private QualityPage(IBrowserContext context, IPage page)
    {
        _context = context;
        Page = page;
        page.RequestFinished += (_, request) => _transfers.Add(MeasureAsync(request));
        page.Console += (_, message) =>
        {
            if (message.Type is "error" or "warning")
            {
                lock (ConsoleProblems)
                {
                    ConsoleProblems.Add($"{message.Type}: {message.Text}");
                }
            }
        };
        page.PageError += (_, error) =>
        {
            lock (ConsoleProblems)
            {
                ConsoleProblems.Add("pageerror: " + error);
            }
        };
    }

    internal IPage Page { get; }

    internal IBrowserContext Context => _context;

    /// <summary>Console errors, warnings and uncaught page errors (a Content-Security-Policy violation is a console error).</summary>
    internal List<string> ConsoleProblems { get; } = [];

    internal static async Task<QualityPage> OpenAsync(
        BrowserFixture browser,
        string scheme,
        int width,
        int height,
        Func<IBrowserContext, Task>? prepare = null
    )
    {
        var context = await browser
            .Browser.NewContextAsync(
                new BrowserNewContextOptions
                {
                    ColorScheme = scheme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
                    ViewportSize = new ViewportSize { Width = width, Height = height },
                    // The default Content-Security-Policy stays in force: no BypassCSP.
                    BypassCSP = false,
                }
            )
            .ConfigureAwait(false);
        if (prepare is not null)
        {
            await prepare(context).ConfigureAwait(false);
        }

        return new QualityPage(context, await context.NewPageAsync().ConfigureAwait(false));
    }

    /// <summary>
    /// Loads the address and waits until the network is idle (or for <paramref name="waitUntil"/>). A load during which a
    /// resource failed because the runner's network changed is repeated once, see
    /// <see cref="ReloadOnNetworkChangedAsync"/>.
    /// </summary>
    internal async Task<IResponse> GoAsync(Uri address, WaitUntilState waitUntil = WaitUntilState.NetworkIdle)
    {
        var transfers = _transfers.Count;
        var response = await ReloadOnNetworkChangedAsync(
                () =>
                    RetryOnNetworkChangedAsync(() =>
                        Page.GotoAsync(address.ToString(), new PageGotoOptions { WaitUntil = waitUntil })
                    ),
                ConsoleProblems,
                async () =>
                {
                    // The repeated load is cold and counted once, so that the budgets measure the same as without it.
                    _transfers.RemoveRange(transfers, _transfers.Count - transfers);
                    var session = await _context.NewCDPSessionAsync(Page).ConfigureAwait(false);
                    _ = await session.SendAsync("Network.clearBrowserCache").ConfigureAwait(false);
                    await session.DetachAsync().ConfigureAwait(false);
                }
            )
            .ConfigureAwait(false);
        return response ?? throw new InvalidOperationException($"No response for {address}.");
    }

    /// <summary>
    /// Runs the load and, if it added the console error of a resource that failed on a changed network (a flake of the
    /// runner), drops exactly that entry, calls <paramref name="reset"/> and loads once more. Every other problem stays, and
    /// so does a network change of the second load.
    /// </summary>
    internal static async Task<T> ReloadOnNetworkChangedAsync<T>(
        Func<Task<T>> load,
        List<string> problems,
        Func<Task> reset
    )
    {
        const string NetworkChanged = "error: Failed to load resource: net::ERR_NETWORK_CHANGED";
        int start;
        lock (problems)
        {
            start = problems.Count;
        }

        var result = await load().ConfigureAwait(false);
        lock (problems)
        {
            var kept = problems.Skip(start).Where(static p => p != NetworkChanged).ToList();
            if (kept.Count == problems.Count - start)
            {
                return result;
            }

            problems.RemoveRange(start, problems.Count - start);
            problems.AddRange(kept);
        }

        await reset().ConfigureAwait(false);
        return await load().ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the navigation up to three times, repeating it only for the runner flake of a network interface that changed
    /// during the load: Chromium reports <c>net::ERR_NETWORK_CHANGED</c>, or its error page for that failure interrupts
    /// the following navigation. Three attempts, because both were seen one after the other. Every other error, and a
    /// third occurrence, propagates.
    /// </summary>
    internal static async Task<T> RetryOnNetworkChangedAsync<T>(Func<Task<T>> navigate)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await navigate().ConfigureAwait(false);
            }
            catch (PlaywrightException ex)
                when (attempt < 3
                    && (
                        ex.Message.Contains("net::ERR_NETWORK_CHANGED", StringComparison.Ordinal)
                        || ex.Message.Contains(
                            "interrupted by another navigation to \"chrome-error://chromewebdata/\"",
                            StringComparison.Ordinal
                        )
                    )
                ) { }
        }
    }

    /// <summary>
    /// Returns the DOM once Blazor has taken over the head: <c>readTitle</c> yields a non-empty title and two reads
    /// <paramref name="interval"/> apart are identical. The admin shell prerenders two titles (its static one and the one of
    /// <c>HeadOutlet</c>, behind a Blazor marker); the interactive circuit removes the static one only after it has connected. A
    /// capture before that holds two <c>&lt;title&gt;</c> elements in <c>&lt;head&gt;</c> (validator: <c>title not allowed as child
    /// of head</c>), and a slow runner can keep that state stable for longer than one interval, so stability alone is not enough.
    /// </summary>
    internal static async Task<string> SettledContentAsync(
        Func<Task<string>> readContent,
        Func<Task<string>> readTitle,
        TimeSpan interval,
        int maxAttempts = 120,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = string.Empty;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var title = await readTitle().ConfigureAwait(false);
            var html = await readContent().ConfigureAwait(false);
            if (title.Length > 0 && html == previous)
            {
                return html;
            }

            previous = html;
            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException("The page DOM did not settle.");
    }

    /// <summary>The DOM after Blazor has settled (see the static overload).</summary>
    internal Task<string> SettledContentAsync(CancellationToken cancellationToken = default) =>
        SettledContentAsync(
            () => Page.ContentAsync(),
            // Empty while the head holds anything but exactly one title (the prerendered state, see the static overload).
            () =>
                Page.EvaluateAsync<string>(
                    "() => document.head.querySelectorAll('title').length === 1 ? document.title : ''"
                ),
            TimeSpan.FromMilliseconds(250),
            cancellationToken: cancellationToken
        );

    /// <summary>Every response of the loads so far, with its transferred bytes.</summary>
    internal async Task<IReadOnlyList<TransferredResource>> TransfersAsync() =>
        await Task.WhenAll(_transfers.ToArray()).ConfigureAwait(false);

    private static async Task<TransferredResource> MeasureAsync(IRequest request)
    {
        var sizes = await request.SizesAsync().ConfigureAwait(false);
        var response = await request.ResponseAsync().ConfigureAwait(false);
        return new TransferredResource(
            request.Url,
            request.ResourceType,
            sizes.ResponseBodySize + sizes.ResponseHeadersSize,
            response?.Status ?? 0
        );
    }

    public async ValueTask DisposeAsync() => await _context.CloseAsync().ConfigureAwait(false);
}
