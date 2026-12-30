namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;

public sealed class AssetMigratorTests
{
    private static async Task AddAsync(
        InMemoryAssetStore store,
        string path,
        string text,
        string type,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        _ = await store.SaveAsync(new AssetPath(path), stream, type, null, ct);
    }

    private static async Task<InMemoryAssetStore> SeedAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await AddAsync(store, "media/a.txt", "alpha", "text/plain", ct);
        await AddAsync(store, "media/b.txt", "beta", "text/plain", ct);
        return store;
    }

    [Test]
    public async Task CopyAsync_CopiesBytesAndType_AndVerifies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryAssetStore();

        var report = await AssetMigrator.CopyAsync(source, target, dryRun: false, ct);

        _ = await Assert.That(report.SourceCount).IsEqualTo(2);
        _ = await Assert.That(report.Copied).IsEqualTo(2);
        _ = await Assert.That(report.TargetCount).IsEqualTo(2);
        _ = await Assert.That(report.Verified).IsTrue();
        var copy = await target.GetAsync(new AssetPath("media/a.txt"), ct);
        _ = await Assert.That(copy!.Info.ContentType).IsEqualTo("text/plain");
        await using var stream = await copy.OpenReadAsync(ct);
        using var reader = new StreamReader(stream);
        _ = await Assert.That(await reader.ReadToEndAsync(ct)).IsEqualTo("alpha");
    }

    [Test]
    public async Task CopyAsync_DryRun_WritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryAssetStore();

        var report = await AssetMigrator.CopyAsync(source, target, dryRun: true, ct);

        _ = await Assert.That(report.Copied).IsEqualTo(2);
        _ = await Assert.That(report.TargetCount).IsEqualTo(0);
    }

    [Test]
    public async Task CopyAsync_Repeated_SkipsIdenticalAndReportsDifferent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryAssetStore();
        _ = await AssetMigrator.CopyAsync(source, target, false, ct);
        await AddAsync(target, "media/c.txt", "gamma", "text/plain", ct);
        var changed = new InMemoryAssetStore();
        await AddAsync(changed, "media/a.txt", "different", "text/plain", ct);

        var again = await AssetMigrator.CopyAsync(source, target, false, ct);
        var clash = await AssetMigrator.CopyAsync(changed, target, false, ct);

        _ = await Assert.That(again.Skipped).IsEqualTo(2);
        _ = await Assert.That(clash.Verified).IsFalse();
        _ = await Assert.That(clash.Mismatches).Contains("media/a.txt");
    }
}
