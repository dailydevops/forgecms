namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class ContentRootWatcherPublishAtTests
{
    private static string Doc(string publishAt) => $"---\ntitle: T\npublishAt: \"{publishAt}\"\n---\nx\n";

    [Test]
    public async Task HandEditedPublishAt_IsEvaluatedAgainstTheClockOfTheHost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero));
        await using var h = await new WatcherHarness(configure: s => s.AddSingleton<TimeProvider>(clock)).StartAsync(
            ct
        );

        h.Write("docs/past.md", Doc("2027-03-01T09:00:00Z"));
        h.Write("docs/future.md", Doc("2027-03-01T11:00:00Z"));
        _ = await h.Content.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        var index = h.Services.GetRequiredService<IContentRouteIndex>();

        var past = await index.GetAddressAsync(new ContentPath("docs/past.md"), ct);
        var future = await index.GetAddressAsync(new ContentPath("docs/future.md"), ct);

        _ = await Assert.That(past!.IsDraft).IsFalse();
        _ = await Assert.That(future!.IsDraft).IsTrue();
    }
}
