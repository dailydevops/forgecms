namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class ContentRootWatcherPublishAtTests
{
    private static string Doc(string publishAt) => $"---\ntitle: T\npublishAt: \"{publishAt}\"\n---\nx\n";

    [Test]
    public async Task HandEditedPublishAt_IsEvaluatedAgainstTheClockOfTheHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new DebounceClock(TimeSpan.FromMilliseconds(50));
        clock.SetUtcNow(new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero));
        await using var h = await new WatcherHarness(configure: s => s.AddSingleton<TimeProvider>(clock)).StartAsync(
            ct
        );

        // Both files are on disk before the one signal, so one debounce wait ends in one pass.
        h.Fixture.Write("docs/past.md", Doc("2027-03-01T09:00:00Z"));
        h.Fixture.Write("docs/future.md", Doc("2027-03-01T11:00:00Z"));
        h.Trigger();
        await clock.WaitForTimersAsync(1, ct);
        clock.AdvanceInterval();
        _ = await h.Content.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        var index = h.Services.GetRequiredService<IContentRouteIndex>();

        var past = await index.GetAddressAsync(new ContentPath("docs/past.md"), ct);
        var future = await index.GetAddressAsync(new ContentPath("docs/future.md"), ct);

        _ = await Assert.That(past!.IsDraft).IsFalse();
        _ = await Assert.That(future!.IsDraft).IsTrue();
    }
}
