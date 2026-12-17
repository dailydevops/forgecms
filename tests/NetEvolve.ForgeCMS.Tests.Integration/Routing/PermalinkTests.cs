namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.Logging;

public class PermalinkTests
{
    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage> pages,
        Action<ForgeCmsOptions>? options = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages, options, cancellationToken: ct);

    [Test]
    public async Task Permalink_ServesThePageAndTheDerivedAddressRedirects(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("permalink", "/hello/world")))],
            ct: ct
        );

        var moved = await host.GetAsync("/about", "?ref=mail", cancellationToken: ct);
        var served = await host.GetAsync("/hello/world", cancellationToken: ct);

        _ = await Assert.That(moved.Status).IsEqualTo(301);
        _ = await Assert.That(moved.Header("Location")).IsEqualTo("/hello/world?ref=mail");
        _ = await Assert.That(served.Status).IsEqualTo(200);
        _ = await Assert.That(served.Body).Contains("<h1>About</h1>");
    }

    [Test]
    public async Task Permalink_OfADraft_RevealsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "pages/wip.md",
                    "WIP",
                    "text",
                    StandardSite.Meta(("permalink", "/hidden/place"), ("draft", true))
                ),
            ],
            ct: ct
        );

        var derived = await host.GetAsync("/wip", cancellationToken: ct);
        var permalink = await host.GetAsync("/hidden/place", cancellationToken: ct);

        foreach (var response in new[] { derived, permalink })
        {
            _ = await Assert.That(response.Status).IsEqualTo(404);
            _ = await Assert.That(response.Header("Location")).IsEmpty();
            _ = await Assert.That(response.Body).DoesNotContain("WIP");
        }

        _ = await Assert.That(derived.Body).DoesNotContain("hidden");
    }

    [Test]
    public async Task Permalink_BelowAHostReservedPrefix_IsRejectedByTheCore_WhenTheIndexIgnoresThePrefixes(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("permalink", "/api/landing")))],
            o => o.ReservedPrefixes.Add("/api"),
            ct
        );

        var derived = await host.GetAsync("/about", cancellationToken: ct);
        var permalink = await host.GetAsync("/api/landing", cancellationToken: ct);

        _ = await Assert.That(derived.Status).IsEqualTo(404);
        _ = await Assert.That(derived.Header("Location")).IsEmpty();
        _ = await Assert.That(permalink.Status).IsEqualTo(404);
        _ = await Assert.That(permalink.Body).IsEmpty();
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning
                    && e.Message.Contains("not a valid site address", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    [Arguments("/_forgecms/x")]
    [Arguments("/_FORGECMS")]
    public async Task Permalink_BelowTheForgeCmsPrefix_IsIgnoredAndThePageStaysAtItsDerivedAddress(
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("pages/about.md", "About", "text", StandardSite.Meta(("permalink", permalink)))],
            ct: ct
        );

        var derived = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(derived.Status).IsEqualTo(200);
        _ = await Assert.That(derived.Body).Contains("<h1>About</h1>");
    }

    [Test]
    public async Task Permalink_Collision_Answers404ForBoth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage("pages/a.md", "A", "x", StandardSite.Meta(("permalink", "/same"))),
                new SeedPage("pages/b.md", "B", "x", StandardSite.Meta(("permalink", "/same"))),
            ],
            ct: ct
        );

        var shared = await host.GetAsync("/same", cancellationToken: ct);

        _ = await Assert.That(shared.Status).IsEqualTo(404);
    }
}
