namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;

/// <summary>The debounce follows the clock of the host, so the tests control it and never wait for real time.</summary>
public class ContentRootWatcherDebounceTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);

    private static string Doc(string name) => $"---\ntitle: {name}\n---\nx\n";

    [Test]
    public async Task SignalsBetweenWrites_InsideTheWindow_GiveOnePassAndOneEventPerFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new DebounceClock(Debounce);
        await using var h = await new WatcherHarness(configure: s => s.AddSingleton<TimeProvider>(clock)).StartAsync(
            ct
        );

        h.Write("docs/a.md", Doc("A"));
        await clock.WaitForTimersAsync(1, ct);
        h.Write("docs/b.md", Doc("B"));
        clock.AdvanceInterval();
        // The second signal came inside the window: the watcher waits once more instead of running a pass.
        await clock.WaitForTimersAsync(2, ct);
        h.Write("docs/c.md", Doc("C"));
        _ = await Assert.That(h.Content.Events).IsEmpty();
        clock.AdvanceInterval();
        await clock.WaitForTimersAsync(3, ct);
        _ = await Assert.That(h.Content.Events).IsEmpty();
        clock.AdvanceInterval();
        var events = await h.Content.WaitAsync(e => e.Count == 3, WatcherHarness.Timeout);

        _ = await Assert.That(events.Select(e => e.Path.Value).Distinct().Count()).IsEqualTo(3);
        _ = await Assert.That(clock.Created).IsEqualTo(3);
    }

    [Test]
    public async Task APauseLongerThanTheWindow_GivesASecondPass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var clock = new DebounceClock(Debounce);
        await using var h = await new WatcherHarness(configure: s => s.AddSingleton<TimeProvider>(clock)).StartAsync(
            ct
        );

        h.Write("docs/a.md", Doc("A"));
        await clock.WaitForTimersAsync(1, ct);
        clock.AdvanceInterval();
        var first = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        h.Write("docs/b.md", Doc("B"));
        await clock.WaitForTimersAsync(2, ct);
        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(1);
        clock.AdvanceInterval();
        var second = await h.Content.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);

        _ = await Assert.That(first.Select(e => e.Path.Value)).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(second.Select(e => e.Path.Value).Order()).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
    }
}
