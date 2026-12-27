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

    /// <summary>Loads the address and waits until the network is idle.</summary>
    internal async Task<IResponse> GoAsync(Uri address)
    {
        var response = await Page.GotoAsync(
                address.ToString(),
                new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle }
            )
            .ConfigureAwait(false);
        return response ?? throw new InvalidOperationException($"No response for {address}.");
    }

    /// <summary>Every response of the loads so far, with its transferred bytes.</summary>
    internal async Task<IReadOnlyList<TransferredResource>> TransfersAsync() =>
        await Task.WhenAll(_transfers.ToArray()).ConfigureAwait(false);

    private static async Task<TransferredResource> MeasureAsync(IRequest request)
    {
        var sizes = await request.SizesAsync().ConfigureAwait(false);
        return new TransferredResource(
            request.Url,
            request.ResourceType,
            sizes.ResponseBodySize + sizes.ResponseHeadersSize
        );
    }

    public async ValueTask DisposeAsync() => await _context.CloseAsync().ConfigureAwait(false);
}
