namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The version of an unchanged file is not computed again; a changed file gets a new one.</summary>
public class FlatFileAssetStoreVersionTests
{
    private const string Relative = "media/a.png";

    private static readonly AssetPath Asset = new(Relative);
    private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static IAssetStore StoreOf(FlatFileFixture fixture) => fixture.Services.GetRequiredService<IAssetStore>();

    private static string Write(FlatFileFixture fixture, string content, DateTime modified)
    {
        fixture.Write(Relative, content);
        var full = Path.Combine(fixture.Root, Relative);
        File.SetLastWriteTimeUtc(full, modified);
        return full;
    }

    private static async Task<string> VersionAsync(IAssetStore store, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handle = await store.GetAsync(Asset, ct);
        return handle!.Info.Version.Value;
    }

    private static string HashOf(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    [Test]
    public async Task Get_UnchangedFile_DoesNotReadItAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var full = Write(fixture, "data", Old);
        var store = StoreOf(fixture);
        _ = await VersionAsync(store, ct);

        // Nobody else can open the file now, so any read of it fails.
        await using var locked = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.None);

        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf("data"));
        var listed = await store.ListAsync(new AssetQuery(Page: 1, PageSize: 10), ct);
        _ = await Assert.That(listed.Items.Single().Version.Value).IsEqualTo(HashOf("data"));
    }

    [Test]
    [Arguments("DATA", 1)]
    [Arguments("longer data", 0)]
    public async Task Get_ChangedFile_HasNewVersion(string content, int laterSeconds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(content);
        using var fixture = new FlatFileFixture();
        _ = Write(fixture, "data", Old);
        var store = StoreOf(fixture);
        _ = await VersionAsync(store, ct);

        _ = Write(fixture, content, Old.AddSeconds(laterSeconds));

        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf(content));
    }

    // Two writes within one timestamp tick: a file written a moment ago is hashed every time.
    [Test]
    public async Task Get_JustWrittenFile_IsNotCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var now = DateTime.UtcNow;
        _ = Write(fixture, "data", now);
        var store = StoreOf(fixture);
        _ = await VersionAsync(store, ct);

        _ = Write(fixture, "DATA", now);

        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf("DATA"));
    }

    [Test]
    public async Task SaveAndDelete_CompareTheBytesNotTheCachedVersion(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        _ = Write(fixture, "data", Old);
        var store = StoreOf(fixture);
        var cached = new AssetVersion(await VersionAsync(store, ct));

        // Same size and modification time: only the bytes tell.
        _ = Write(fixture, "DATA", Old);

        _ = await Assert.That(async () => await store.DeleteAsync(Asset, cached, ct)).Throws<AssetConflictException>();
        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf("DATA"));
        using var content = new MemoryStream("next"u8.ToArray());
        _ = await Assert
            .That(async () => await store.SaveAsync(Asset, content, "image/png", cached, ct))
            .Throws<AssetConflictException>();
    }

    [Test]
    public async Task Save_ForgetsTheCachedVersion(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var full = Write(fixture, "data", Old);
        var store = StoreOf(fixture);
        var version = new AssetVersion(await VersionAsync(store, ct));

        using var content = new MemoryStream("DATA"u8.ToArray());
        _ = await store.SaveAsync(Asset, content, "image/png", version, ct);
        File.SetLastWriteTimeUtc(full, Old);

        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf("DATA"));
    }

    [Test]
    public async Task Delete_ForgetsTheCachedVersion(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        _ = Write(fixture, "data", Old);
        var store = StoreOf(fixture);
        await store.DeleteAsync(Asset, new AssetVersion(await VersionAsync(store, ct)), ct);

        _ = Write(fixture, "DATA", Old);

        _ = await Assert.That(await VersionAsync(store, ct)).IsEqualTo(HashOf("DATA"));
    }

    [Test]
    public async Task Http_ConditionalHeadAndRange_FollowTheFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var body = new string('a', 100) + new string('b', 100);
        _ = Write(fixture, body, Old);
        var store = StoreOf(fixture);
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s => s.AddSingleton(store),
            cancellationToken: ct
        );

        var first = await host.GetAsync("/media/a.png", cancellationToken: ct);
        var etag = first.Header("ETag");
        var same = await host.GetAsync("/media/a.png", headers: h => h.IfNoneMatch = etag, cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/media/a.png", cancellationToken: ct);
        var range = await host.GetAsync("/media/a.png", headers: h => h.Range = "bytes=0-99", cancellationToken: ct);
        var changed = new string('c', body.Length);
        _ = Write(fixture, changed, Old.AddSeconds(1));
        var next = await host.GetAsync("/media/a.png", headers: h => h.IfNoneMatch = etag, cancellationToken: ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(same.Status).IsEqualTo(304);
        _ = await Assert.That(same.Header("ETag")).IsEqualTo(etag);
        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Header("Content-Length")).IsEqualTo("200");
        _ = await Assert.That(range.Status).IsEqualTo(206);
        _ = await Assert.That(range.Body).IsEqualTo(body[..100]);
        _ = await Assert.That(next.Status).IsEqualTo(200);
        _ = await Assert.That(next.Header("ETag")).IsNotEqualTo(etag);
        _ = await Assert.That(next.Body).IsEqualTo(changed);
    }

    // The cache is bounded; dropping it only costs another hash.
    [Test]
    public async Task List_MoreFilesThanTheCacheHolds_KeepsTheRightVersions(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        const int files = 10_001;
        for (var i = 0; i < files; i++)
        {
            fixture.Write($"media/{i}.png", "data");
            File.SetLastWriteTimeUtc(Path.Combine(fixture.Root, $"media/{i}.png"), Old);
        }

        var listed = await StoreOf(fixture).ListAsync(new AssetQuery(PageSize: files), ct);

        _ = await Assert.That(listed.Items.Count).IsEqualTo(files);
        _ = await Assert.That(listed.Items.Select(i => i.Version.Value).Distinct().Single()).IsEqualTo(HashOf("data"));
    }
}
