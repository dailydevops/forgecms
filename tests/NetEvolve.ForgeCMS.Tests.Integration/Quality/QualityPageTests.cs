namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Microsoft.Playwright;

/// <summary>The navigation retry and the DOM settle wait of <see cref="QualityPage"/>, without a browser.</summary>
public class QualityPageTests
{
    private const string Interrupted =
        "Navigation to \"http://x/\" is interrupted by another navigation to \"chrome-error://chromewebdata/\"";

    private const string NetworkChanged = "error: Failed to load resource: net::ERR_NETWORK_CHANGED";

    [Test]
    public async Task Navigation_RetriesWhenTheErrorPageInterrupts()
    {
        var calls = 0;
        var result = await QualityPage.RetryOnNetworkChangedAsync(() =>
            ++calls == 1 ? throw new PlaywrightException(Interrupted) : Task.FromResult(7)
        );

        _ = await Assert.That(result).IsEqualTo(7);
        _ = await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Navigation_RetriesTheErrorPageThatFollowsANetworkChange()
    {
        var calls = 0;
        var result = await QualityPage.RetryOnNetworkChangedAsync(() =>
            ++calls switch
            {
                1 => throw new PlaywrightException("net::ERR_NETWORK_CHANGED at http://x/"),
                2 => throw new PlaywrightException(Interrupted),
                _ => Task.FromResult(7),
            }
        );

        _ = await Assert.That(result).IsEqualTo(7);
        _ = await Assert.That(calls).IsEqualTo(3);
    }

    [Test]
    public async Task Navigation_DoesNotRetryAnInterruptionByAnotherPage()
    {
        var calls = 0;
        _ = await Assert.ThrowsAsync<PlaywrightException>(() =>
            QualityPage.RetryOnNetworkChangedAsync<int>(() =>
            {
                calls++;
                throw new PlaywrightException(
                    "Navigation to \"http://x/\" is interrupted by another navigation to \"http://y/\""
                );
            })
        );
        _ = await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task Navigation_RetriesOnNetworkChanged()
    {
        var calls = 0;
        var result = await QualityPage.RetryOnNetworkChangedAsync(() =>
            ++calls == 1 ? throw new PlaywrightException("net::ERR_NETWORK_CHANGED at http://x/") : Task.FromResult(7)
        );

        _ = await Assert.That(result).IsEqualTo(7);
        _ = await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Navigation_DoesNotRetryOtherErrorsAndGivesUpAfterThreeAttempts()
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

        var persistent = 0;
        _ = await Assert.ThrowsAsync<PlaywrightException>(() =>
            QualityPage.RetryOnNetworkChangedAsync<int>(() =>
            {
                persistent++;
                throw new PlaywrightException("net::ERR_NETWORK_CHANGED");
            })
        );
        _ = await Assert.That(persistent).IsEqualTo(3);
    }

    [Test]
    public async Task Load_IsRepeatedOnceAfterAResourceFailedOnANetworkChange()
    {
        List<string> problems = [];
        var loads = 0;
        var resets = 0;

        var result = await QualityPage.ReloadOnNetworkChangedAsync(
            () =>
            {
                if (++loads == 1)
                {
                    problems.Add(NetworkChanged);
                }

                return Task.FromResult(loads);
            },
            problems,
            () =>
            {
                resets++;
                return Task.CompletedTask;
            }
        );

        _ = await Assert.That(result).IsEqualTo(2);
        _ = await Assert.That(resets).IsEqualTo(1);
        _ = await Assert.That(problems).IsEmpty();
    }

    [Test]
    public async Task Load_KeepsEveryOtherProblemOfTheRepeatedLoad()
    {
        string[] real =
        [
            "error: Failed to load resource: net::ERR_CONNECTION_REFUSED",
            "warning: Failed to load resource: net::ERR_NETWORK_CHANGED",
            "pageerror: net::ERR_NETWORK_CHANGED",
        ];
        List<string> problems = ["error: before the load"];
        var loads = 0;

        _ = await QualityPage.ReloadOnNetworkChangedAsync(
            () =>
            {
                if (++loads == 1)
                {
                    problems.AddRange(real);
                    problems.Add(NetworkChanged);
                }

                return Task.FromResult(loads);
            },
            problems,
            () => Task.CompletedTask
        );

        _ = await Assert.That(loads).IsEqualTo(2);
        _ = await Assert.That(problems).IsEquivalentTo(["error: before the load", .. real]);
    }

    [Test]
    public async Task Load_IsNotRepeatedForOtherProblems()
    {
        List<string> problems = [];
        var loads = 0;

        _ = await QualityPage.ReloadOnNetworkChangedAsync(
            () =>
            {
                problems.Add("error: Failed to load resource: net::ERR_CONNECTION_REFUSED");
                return Task.FromResult(++loads);
            },
            problems,
            () => Task.CompletedTask
        );

        _ = await Assert.That(loads).IsEqualTo(1);
        _ = await Assert.That(problems.Count).IsEqualTo(1);
    }

    // The load that follows replaces the page: it is the reload, and it has to come up clean.
    [Test]
    public async Task Load_DropsANetworkChangeLoggedSinceThePreviousLoad()
    {
        List<string> problems = ["error: real", NetworkChanged];
        var loads = 0;

        _ = await QualityPage.ReloadOnNetworkChangedAsync(
            () => Task.FromResult(++loads),
            problems,
            () => Task.CompletedTask
        );

        _ = await Assert.That(loads).IsEqualTo(1);
        _ = await Assert.That(problems).IsEquivalentTo(["error: real"]);
    }

    [Test]
    public async Task Load_KeepsARepeatedNetworkChangeAsAProblem()
    {
        List<string> problems = [];
        var loads = 0;

        _ = await QualityPage.ReloadOnNetworkChangedAsync(
            () =>
            {
                problems.Add(NetworkChanged);
                return Task.FromResult(++loads);
            },
            problems,
            () => Task.CompletedTask
        );

        _ = await Assert.That(loads).IsEqualTo(2);
        _ = await Assert.That(problems).IsEquivalentTo([NetworkChanged]);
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
