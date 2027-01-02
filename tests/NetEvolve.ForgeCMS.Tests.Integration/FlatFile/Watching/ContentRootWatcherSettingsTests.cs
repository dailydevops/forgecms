namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>A settings save writes <c>forgecms.yaml</c>; the watcher must not report that write a second time.</summary>
public class ContentRootWatcherSettingsTests
{
    private sealed class Sample
    {
        public string Label { get; set; } = "default";
    }

    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    private static Dictionary<string, object?> Values(string label) => new() { ["Label"] = label };

    private static async Task SentinelAsync(WatcherHarness h, string name)
    {
        var count = h.Content.Events.Count;
        h.Write($"docs/{name}.md", "---\ntitle: S\n---\nBody\n");
        _ = await h.Content.WaitAsync(e => e.Count > count, WatcherHarness.Timeout);
    }

    private static async Task ExternalEditAsync(WatcherHarness h, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var file = Path.Combine(h.Fixture.Root, "forgecms.yaml");
        await File.AppendAllTextAsync(file, "# edited by hand\n", ct);
    }

    [Test]
    public async Task SettingsSave_IsAuditedOnce_WithTheActor(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = new WatcherHarness(configure: s => new Builder(s).AddSiteSettings<Sample>("sample"));
        _ = await h.StartAsync(ct);

        var result = await h
            .Services.GetRequiredService<ISiteSettings>()
            .SaveAsync(
                "sample",
                new Dictionary<string, string?> { ["Label"] = "changed" },
                new CmsActor("user-me"),
                ct
            );
        h.Trigger();
        await SentinelAsync(h, "a");

        _ = await Assert.That(result.IsValid).IsTrue();
        var page = await h
            .Services.GetRequiredService<IAuditStore>()
            .ReadAsync(new AuditQuery(AuditQuery.MaxPageSize, targetType: AuditTargetType.Settings), ct);
        var entry = page.Entries.Single();
        _ = await Assert.That(entry.SubjectId).IsEqualTo("user-me");
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
    }

    [Test]
    public async Task ExternalEdit_AfterAStoreWrite_IsStillReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        await h.Services.GetRequiredService<ISiteSettingsStore>().WriteAsync("sample", Values("changed"), ct);
        h.Trigger();
        await SentinelAsync(h, "a");
        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(0);

        await ExternalEditAsync(h, ct);
        h.Trigger();
        await SentinelAsync(h, "b");

        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task SeveralStoreWrites_BeforeThePass_RaiseNoEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);
        var store = h.Services.GetRequiredService<ISiteSettingsStore>();

        await store.WriteAsync("sample", Values("first"), ct);
        await store.WriteAsync("sample", Values("second"), ct);
        h.Trigger();
        await SentinelAsync(h, "a");

        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ExternalEdit_NotYetSeenAtAStoreWrite_IsStillReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var h = await new WatcherHarness().StartAsync(ct);

        await ExternalEditAsync(h, ct);
        await h.Services.GetRequiredService<ISiteSettingsStore>().WriteAsync("sample", Values("changed"), ct);
        h.Trigger();
        await SentinelAsync(h, "a");

        _ = await Assert.That(h.Configuration.Events.Count).IsEqualTo(1);
    }
}
