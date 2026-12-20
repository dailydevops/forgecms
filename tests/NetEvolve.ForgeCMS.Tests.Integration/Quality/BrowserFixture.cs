namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;
using TUnit.Core.Interfaces;

/// <summary>
/// One Chromium for the test session. When no browser is installed the tests fail with the install command; they are never skipped.
/// </summary>
public sealed class BrowserFixture : IAsyncInitializer, IAsyncDisposable
{
    private IPlaywright? _playwright;

    internal IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        try
        {
            Browser = await _playwright.Chromium.LaunchAsync().ConfigureAwait(false);
        }
        catch (PlaywrightException exception)
        {
            throw new InvalidOperationException(
                "Chromium for Playwright is not installed or cannot start. The Quality tests never skip: install it once with "
                    + "'pwsh tests/NetEvolve.ForgeCMS.Tests.Integration/bin/Debug/net11.0/playwright.ps1 install chromium' "
                    + $"(Linux CI: 'install --with-deps chromium'). Playwright said: {exception.Message}",
                exception
            );
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.CloseAsync().ConfigureAwait(false);
        }

        _playwright?.Dispose();
    }
}
