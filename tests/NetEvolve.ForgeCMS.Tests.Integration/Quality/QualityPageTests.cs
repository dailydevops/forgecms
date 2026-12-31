namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>The navigation retry and the DOM settle wait of <see cref="QualityPage"/>, without a browser.</summary>
public class QualityPageTests
{
    [Test]
    public async Task Navigation_RetriesOnceOnNetworkChanged()
    {
        var calls = 0;
        var result = await QualityPage.RetryOnNetworkChangedAsync(() =>
            ++calls == 1 ? throw new PlaywrightException("net::ERR_NETWORK_CHANGED at http://x/") : Task.FromResult(7)
        );

        _ = await Assert.That(result).IsEqualTo(7);
        _ = await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Navigation_DoesNotRetryOtherErrorsOrASecondFailure()
    {
        var other = 0;
        _ = await Assert.ThrowsAsync<PlaywrightException>(() =>
            QualityPage.RetryOnNetworkChangedAsync<int>(() =>
            {
                other++;
                throw new PlaywrightException("net::ERR_CONNECTION_REFUSED");
            })
        );
        _ = await Assert.That(other).IsEqualTo(1);

        var twice = 0;
        _ = await Assert.ThrowsAsync<PlaywrightException>(() =>
            QualityPage.RetryOnNetworkChangedAsync<int>(() =>
            {
                twice++;
                throw new PlaywrightException("net::ERR_NETWORK_CHANGED");
            })
        );
        _ = await Assert.That(twice).IsEqualTo(2);
    }

    [Test]
    public async Task SettledContent_WaitsUntilTitleIsPresentAndDomIsStable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The first reads show the racing DOM (state comment before the title, no title yet).
        string[] dom =
        [
            "<head><!--Blazor:{}--></head>",
            "<head><!--Blazor:{}--><title>a</title></head>",
            "<head><title>a</title></head>",
            "<head><title>a</title></head>",
        ];
        string[] titles = ["", "a", "a", "a"];
        var i = 0;
        var j = 0;

        var html = await QualityPage.SettledContentAsync(
            () => Task.FromResult(dom[Math.Min(i++, dom.Length - 1)]),
            () => Task.FromResult(titles[Math.Min(j++, titles.Length - 1)]),
            TimeSpan.Zero,
            cancellationToken: cancellationToken
        );

        _ = await Assert.That(html).IsEqualTo("<head><title>a</title></head>");
    }

    [Test]
    public async Task SettledContent_ThrowsWhenTheDomNeverSettles()
    {
        var n = 0;
        _ = await Assert.ThrowsAsync<TimeoutException>(() =>
            QualityPage.SettledContentAsync(
                () => Task.FromResult((n++).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                () => Task.FromResult("t"),
                TimeSpan.Zero,
                5
            )
        );
    }
}
