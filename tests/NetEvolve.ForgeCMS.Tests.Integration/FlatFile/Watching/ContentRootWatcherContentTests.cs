namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class ContentRootWatcherContentTests
{
    private static string Doc(string title, string body = "text") => $"---\ntitle: {title}\n---\n{body}\n";

    // Events are published in order: when the sentinel of a later change has arrived, anything the change before
    // it would have produced twice is already in the list.
    private static async Task<IReadOnlyList<ContentChanged>> SentinelAsync(WatcherHarness h, string name)
    {
        h.Write($"docs/{name}.md", Doc(name));
        return await h.Content.WaitAsync(e => e.Any(x => x.Path.Value == $"docs/{name}.md"), WatcherHarness.Timeout);
    }

    [Test]
    public async Task Create_RaisesExactlyOneCreatedEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("docs/a.md", Doc("A"));
        var events = await SentinelAsync(h, "zz1");

        var created = events.Where(e => e.Path.Value == "docs/a.md").ToList();
        _ = await Assert.That(created.Count).IsEqualTo(1);
        _ = await Assert.That(created[0].Kind).IsEqualTo(ChangeKind.Created);
        _ = await Assert.That(created[0].Version).IsNotNull();
        _ = await Assert.That(events.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Update_RaisesExactlyOneUpdatedEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var started = await new WatcherHarness().StartAsync(ct);
        started.Write("docs/b.md", Doc("B"));
        _ = await started.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        started.Write("docs/b.md", Doc("B2"));
        var events = await SentinelAsync(started, "zz2");

        var updated = events.Where(e => e.Path.Value == "docs/b.md" && e.Kind == ChangeKind.Updated).ToList();
        _ = await Assert.That(updated.Count).IsEqualTo(1);
        _ = await Assert.That(events.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Delete_RaisesExactlyOneDeletedEventWithTheId(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        h.Write("docs/a.md", Doc("A"));
        var created = (await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout))[0];

        h.Delete("docs/a.md");
        var events = await h.Content.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz3");

        var deleted = h.Content.Events.Where(e => e.Kind == ChangeKind.Deleted).ToList();
        _ = await Assert.That(deleted.Count).IsEqualTo(1);
        _ = await Assert.That(deleted[0].ContentId).IsEqualTo(created.ContentId);
        _ = await Assert.That(deleted[0].Version).IsNull();
        _ = await Assert.That(events.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Rename_RaisesDeletedAndCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/old.md", Doc("Old"));
        _ = await h.StartAsync(ct);

        h.Move("docs/old.md", "docs/new.md");
        var events = await h.Content.WaitAsync(e => e.Count == 2, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz4");

        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(3);
        _ = await Assert.That(events.Single(e => e.Kind == ChangeKind.Deleted).Path.Value).IsEqualTo("docs/old.md");
        _ = await Assert.That(events.Single(e => e.Kind == ChangeKind.Created).Path.Value).IsEqualTo("docs/new.md");
    }

    [Test]
    public async Task Burst_OneEventPerFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        // All writes are on disk before the first signal: a pass can never see half of the burst, however long the
        // machine stalls between two writes. (Signalling after every write let a stall longer than the debounce
        // interval split the burst into two passes, which reports a created and then an updated event.)
        for (var i = 0; i < 10; i++)
        {
            h.Fixture.Write($"docs/p{i}.md", Doc($"P{i}"));
            h.Fixture.Write($"docs/p{i}.md", Doc($"P{i} again"));
        }

        for (var i = 0; i < 20; i++)
        {
            h.Trigger();
        }

        _ = await SentinelAsync(h, "zz5");

        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(11);
        _ = await Assert
            .That(h.Content.Events.Select(e => e.Path.Value).Distinct(StringComparer.Ordinal).Count())
            .IsEqualTo(11);
    }

    [Test]
    public async Task Draft_IsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("docs/d.md", "---\ntitle: D\ndraft: true\n---\nx\n");
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Path.Value).IsEqualTo("docs/d.md");
    }

    [Test]
    public async Task StoreWrite_IsReportedOnce_AndALaterExternalEditOnceMore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath("docs/s.md"),
            Title = "S",
            Body = "one",
        };

        var saved = await h.SendAsync<NetEvolve.ForgeCMS.Abstractions.Messaging.SaveContent, ContentItem>(
            new(item, null),
            ct
        );
        _ = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz6");

        // the command published one event, the watcher none
        _ = await Assert.That(h.Content.Events.Count(e => e.Path.Value == "docs/s.md")).IsEqualTo(1);

        h.Write("docs/s.md", Doc("S external"));
        var events = await h.Content.WaitAsync(
            e => e.Count(x => x.Path.Value == "docs/s.md") == 2,
            WatcherHarness.Timeout
        );
        _ = await SentinelAsync(h, "zz6b");

        var forS = h.Content.Events.Where(e => e.Path.Value == "docs/s.md").ToList();
        _ = await Assert.That(forS.Count).IsEqualTo(2);
        _ = await Assert.That(forS[1].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(forS[1].Version).IsNotEqualTo(saved.Version);
        _ = await Assert.That(events.Count).IsGreaterThanOrEqualTo(3);
    }

    [Test]
    public async Task StoreDelete_IsReportedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("docs/x.md", Doc("X"));
        _ = await h.StartAsync(ct);
        var item = (await h.Store.GetAsync(new ContentPath("docs/x.md"), default))!;

        await h.SendAsync(new DeleteContent(item.Path, item.Version!.Value), ct);
        _ = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        _ = await SentinelAsync(h, "zz7");

        _ = await Assert.That(h.Content.Events.Count(e => e.Path.Value == "docs/x.md")).IsEqualTo(1);
        _ = await Assert.That(h.Content.Events[0].Kind).IsEqualTo(ChangeKind.Deleted);
    }

    [Test]
    public async Task ConfigurationChange_AddingACollection_TakesEffectWithoutRestart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("notes/n.md", Doc("N"));
        _ = await h.StartAsync(ct);

        h.Write(
            "forgecms.yaml",
            FlatFileFixture.Config
                + "\n  - name: notes\n    folder: notes\n    urlPattern: /notes/{path}\n    defaultSlot: PageLayout\n"
        );
        var configEvents = await h.Configuration.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(configEvents[0].Kind).IsEqualTo(ChangeKind.Updated);
        _ = await Assert.That(events[0].Path.Value).IsEqualTo("notes/n.md");
        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Created);
        var provider = h.Services.GetRequiredService<ISiteConfigurationProvider>();
        _ = await Assert.That(provider.Current.Collections.Any(c => c.Name == "notes")).IsTrue();
        var page = await h.Store.QueryAsync(new ContentQuery("notes", 10, true), ct);
        _ = await Assert.That(page.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task ConfigurationChange_DroppingACollection_ReportsItsFilesAsDeleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness();
        h.Write("blog/b.md", Doc("B"));
        _ = await h.StartAsync(ct);

        h.Write(
            "forgecms.yaml",
            "site:\n  title: Test Site\n  baseUrl: https://example.org\ncollections:\n  - name: docs\n    folder: docs\n    urlPattern: /docs/{path}\n    defaultSlot: PageLayout\n"
        );
        var events = await h.Content.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Deleted);
        _ = await Assert.That(events[0].Path.Value).IsEqualTo("blog/b.md");
        _ = await h.Configuration.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);
    }

    [Test]
    public async Task ConfigurationChange_Invalid_KeepsTheLastValidConfigurationAndRaisesNoEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        h.Write("forgecms.yaml", "site: [broken");
        await h.WaitForLogAsync(Microsoft.Extensions.Logging.LogLevel.Error, "Invalid site configuration");
        _ = await SentinelAsync(h, "zz8");

        var provider = h.Services.GetRequiredService<ISiteConfigurationProvider>();
        _ = await Assert.That(provider.Current.Collections.Count).IsEqualTo(2);
        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(0);
        _ = await Assert.That(h.Content.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ConsentTextFileChange_ReloadsTheConfiguration(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string keys =
            "consent:\n  titleKey: t\n  textKey: x\n  acceptLabelKey: a\n  declineLabelKey: d\n  settingsLabelKey: s\n";
        static string Texts(string title) => $"t: {title}\nx: x\na: a\nd: d\ns: s\n";
        await using var h = new WatcherHarness(FlatFileFixture.Config + "\n" + keys);
        h.Write("texts/consent.en.yaml", Texts("First"));
        _ = await h.StartAsync(ct);

        h.Write("texts/consent.en.yaml", Texts("Second"));
        var events = await h.Configuration.WaitAsync(e => e.Count == 1, WatcherHarness.Timeout);

        _ = await Assert.That(events[0].Kind).IsEqualTo(ChangeKind.Updated);
        var provider = h.Services.GetRequiredService<ISiteConfigurationProvider>();
        _ = await Assert.That(provider.Current.ConsentBanner!.Title).IsEqualTo("Second");
    }
}
