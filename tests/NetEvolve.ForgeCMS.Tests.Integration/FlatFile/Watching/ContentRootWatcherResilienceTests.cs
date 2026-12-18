namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.Pulse.Extensibility;

public class ContentRootWatcherResilienceTests
{
    private const string Doc = "---\ntitle: T\n---\nx\n";

    private sealed class ThrowingHandler : IEventHandler<ContentChanged>
    {
        public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return message.Path.Value == "docs/boom.md"
                ? throw new InvalidOperationException("boom")
                : Task.CompletedTask;
        }
    }

    // The root reappears complete in one step, like a remounted volume.
    private static void Restore(WatcherHarness h, params string[] files)
    {
        var staging = h.Fixture.Root + "-staging";
        _ = Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, "forgecms.yaml"), FlatFileFixture.Config);
        foreach (var file in files)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(staging, file))!);
            File.WriteAllText(Path.Combine(staging, file), Doc);
        }

        Directory.Move(staging, h.Fixture.Root);
        h.Trigger();
    }

    [Test]
    public async Task RootRemovedWhileRunning_KeepsTheLastStateAndRecovers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/a.md", Doc);
        _ = await h.StartAsync(ct);

        Directory.Delete(h.Fixture.Root, recursive: true);
        h.Trigger();
        await h.WaitForLogAsync(LogLevel.Warning, "is missing or cannot be read");

        var kept = await h.Store.QueryAsync(new ContentQuery("docs", 10, true), ct);
        _ = await Assert.That(kept.TotalCount).IsEqualTo(1);
        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(0);

        Restore(h, "docs/a.md", "docs/b.md");
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/b.md");
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
    }

    [Test]
    public async Task RootMissingAtStart_WarnsAndStartsWatchingWhenItAppears(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        _ = h.Watcher;
        Directory.Delete(h.Fixture.Root, recursive: true);

        _ = await h.StartAsync(ct);
        await h.WaitForLogAsync(LogLevel.Warning, "is missing or cannot be read");
        Restore(h, "docs/new.md");
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/new.md");
    }

    [Test]
    public async Task LockedFile_WarnsWithThePath_AndOneFurtherPassReportsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        FileStream? locked = null;
        await using var h = new WatcherHarness(beforeFurtherPass: async () =>
        {
            if (locked is not null)
            {
                await locked.DisposeAsync();
            }
        });
        _ = await h.StartAsync(ct);

        _ = Directory.CreateDirectory(Path.Combine(h.Fixture.Root, "media"));
        await using var stream = new FileStream(
            Path.Combine(h.Fixture.Root, "media/a.png"),
            FileMode.Create,
            FileAccess.Write,
            FileShare.None
        );
        locked = stream;
        await stream.WriteAsync("data"u8.ToArray(), ct);
        await stream.FlushAsync(ct);
        h.Trigger();
        await h.WaitForLogAsync(LogLevel.Warning, "'media/a.png' is unreadable or still being written");

        var events = await h.Assets.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        h.Write("media/zz.png", "x");
        _ = await h.Assets.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(h.Assets.Events.Count(e => e.Path.Value == "media/a.png")).IsEqualTo(1);
    }

    [Test]
    public async Task FailingHandler_IsWarnedAboutAndDoesNotStopTheWatcher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(configure: s =>
            _ = s.AddSingleton<IEventHandler<ContentChanged>>(new ThrowingHandler())
        );
        _ = await h.StartAsync(ct);

        h.Write("docs/boom.md", Doc);
        await h.WaitForLogAsync(
            LogLevel.Error,
            "ThrowingHandler failed for the event ContentChanged at 'docs/boom.md'"
        );
        h.Write("docs/ok.md", Doc);
        var events = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/ok.md"), WatcherHarness.Timeout);

        _ = await Assert.That(events.Any(e => e.Path.Value == "docs/ok.md")).IsTrue();
    }

    [Test]
    public async Task ForeignAssetStore_WarnsOnceAndStillReportsContent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(foreignAssetStore: true);
        _ = await h.StartAsync(ct);

        h.Write("media/a.png", "x");
        h.Write("docs/a.md", Doc);
        _ = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(h.Assets.Events.Count).IsEqualTo(0);
        _ = await Assert
            .That(h.Warnings.Count(w => w.Contains("not the flat-file asset store", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task UnreadableConfiguration_DoesNotBreakTheLoop(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Delete("forgecms.yaml");
        await h.WaitForLogAsync(LogLevel.Error, "Invalid site configuration");
        h.Write("docs/a.md", Doc);
        _ = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PollingProvider_ReportsAChange(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness(realPolling: true).StartAsync(ct);

        // The polling provider takes its baseline lazily, so a change right after the start can be missed:
        // keep changing the file until the first event shows up. Delivery, not timing, is what is asserted.
        IReadOnlyList<ContentChanged> events;
        for (var i = 0; ; i++)
        {
            ct.ThrowIfCancellationRequested();
            h.Fixture.Write("docs/p.md", $"---\ntitle: Version {i}\n---\nx\n");
            try
            {
                events = await h.Content.WaitAsync(e => e.Count > 0, TimeSpan.FromSeconds(2));
                break;
            }
            catch (TimeoutException) when (i < 40)
            {
                // not seen yet
            }
        }

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/p.md");
    }

    [Test]
    public async Task UnreadableFolder_IsWarnedAbout_AndTheWatcherRecoversWhenItIsReadable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/locked/x.md", Doc);
        _ = await h.StartAsync(ct);

        var locked = Path.Combine(h.Fixture.Root, "docs/locked");
        using (Permissions.Deny(locked))
        {
            h.Trigger();
            await h.WaitForLogAsync(LogLevel.Warning, "failed. Keeping the last state and trying again");
        }

        h.Write("docs/b.md", Doc);
        var events = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/b.md"), WatcherHarness.Timeout);

        _ = await Assert.That(events.Any(e => e.Path.Value == "docs/b.md")).IsTrue();
    }

    [Test]
    public async Task UnreadableKnownFile_PublishesNoEvent_NotWhileUnreadableNorWhenReadableAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/a.md", Doc);
        _ = await h.StartAsync(ct);

        using (Permissions.Deny(Path.Combine(h.Fixture.Root, "docs/a.md")))
        {
            h.Trigger();
            await h.WaitForLogAsync(LogLevel.Warning, "'docs/a.md' cannot be read");
        }

        h.Trigger();
        h.Write("docs/after.md", Doc);
        var events = await h.Content.WaitAsync(
            e => e.Any(x => x.Path.Value == "docs/after.md"),
            WatcherHarness.Timeout
        );

        _ = await Assert.That(events.Select(e => e.Path.Value).ToArray()).IsEquivalentTo(["docs/after.md"]);
    }

    [Test]
    public async Task UnreadableFile_FailsTheRebuild_IsWarnedAbout_AndIsReportedWhenReadable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        _ = await h.StartAsync(ct);

        h.Fixture.Write("docs/secret.md", Doc);
        using (Permissions.Deny(Path.Combine(h.Fixture.Root, "docs/secret.md")))
        {
            h.Trigger();
            await h.WaitForLogAsync(LogLevel.Warning, "'docs/secret.md' is unreadable or still being written");
        }

        h.Trigger();
        var events = await h.Content.WaitAsync(
            e => e.Any(x => x.Path.Value == "docs/secret.md"),
            WatcherHarness.Timeout
        );

        _ = await Assert.That(events.Any(e => e.Path.Value == "docs/secret.md")).IsTrue();
    }

    [Test]
    public async Task UnreadableConfigurationFile_IsWarnedAbout_AndContentStillFlows(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        using (Permissions.Deny(Path.Combine(h.Fixture.Root, "forgecms.yaml")))
        {
            h.Write("docs/a.md", Doc);
            await h.WaitForLogAsync(LogLevel.Warning, "'forgecms.yaml' is unreadable or still being written");
        }

        _ = await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == "docs/a.md"), WatcherHarness.Timeout);
    }

    [Test]
    public async Task FailingFileWatch_IsRetried_AndAContentRootLostInBetweenIsCaughtUp(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/a.md", Doc);
        h.OnWatch = call =>
        {
            switch (call)
            {
                case 1:
                    throw new IOException("watch failed");
                case 2:
                    Directory.Delete(h.Fixture.Root, recursive: true); // lost right after the watch was opened
                    break;
                default:
                    break;
            }
        };

        _ = await h.StartAsync(ct);
        await h.WaitForLogAsync(LogLevel.Warning, "failed. Keeping the last state and trying again");
        await h.WaitForLogAsync(LogLevel.Warning, "is missing or cannot be read");
        Restore(h, "docs/a.md", "docs/b.md");
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/b.md");
    }
}
