namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

/// <summary>A page with a future <c>publishAt</c> is 404 before and 200 after the instant, without manual invalidation (WP-206).</summary>
public class ScheduledPublishingTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Due = Start.AddHours(1);

    private static IReadOnlyList<SeedPage> Pages() =>
        [
            new SeedPage("posts/stay.md", "Stays", "x", null, StandardSite.Day),
            new SeedPage(
                "posts/soon.md",
                "Soon",
                "Scheduled body",
                StandardSite.Meta(("publishAt", "2027-03-01T09:00:00Z"), ("tags", "news")),
                StandardSite.Day.AddDays(1)
            ),
        ];

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            _ = await Assert.That(DateTime.UtcNow < deadline).IsTrue();
            await Task.Delay(25);
        }
    }

    [Test]
    public async Task Page_Is404Before_And200AfterTheInstant_WithoutInvalidation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new FakeTimeProvider(Start);
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            Pages(),
            services: s => s.AddSingleton<TimeProvider>(clock),
            cancellationToken: ct
        );

        var before = await host.GetAsync("/posts/soon", cancellationToken: ct);
        var overviewBefore = await host.GetAsync("/posts/", cancellationToken: ct);
        var termBefore = await host.GetAsync("/tags/news/", cancellationToken: ct);
        clock.Advance(Due - Start);
        await UntilAsync(async () => (await host.GetAsync("/posts/soon", cancellationToken: ct)).Status == 200);
        var overviewAfter = await host.GetAsync("/posts/", cancellationToken: ct);
        var termAfter = await host.GetAsync("/tags/news/", cancellationToken: ct);

        _ = await Assert.That(before.Status).IsEqualTo(404);
        _ = await Assert.That(overviewBefore.Body).DoesNotContain("Soon");
        _ = await Assert.That(termBefore.Status).IsEqualTo(404);
        _ = await Assert.That(overviewAfter.Body).Contains("Soon");
        _ = await Assert.That(termAfter.Status).IsEqualTo(200);
        _ = await Assert.That(termAfter.Body).Contains("Soon");
    }
}
