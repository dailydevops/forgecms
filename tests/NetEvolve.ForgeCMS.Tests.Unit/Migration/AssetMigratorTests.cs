namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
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

    private sealed class FaultyStore(
        InMemoryAssetStore inner,
        bool hideGet = false,
        bool dropSave = false,
        bool corruptSave = false
    ) : IAssetStore
    {
        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) =>
            hideGet ? ValueTask.FromResult<AssetHandle?>(null) : inner.GetAsync(path, ct);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            inner.ListAsync(query, ct);

        public async ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            if (dropSave)
            {
                return await new InMemoryAssetStore().SaveAsync(path, content, contentType, expectedVersion, ct);
            }

            if (corruptSave)
            {
                using var bad = new MemoryStream([1, 2, 3]);
                return await inner.SaveAsync(path, bad, contentType, expectedVersion, ct);
            }

            return await inner.SaveAsync(path, content, contentType, expectedVersion, ct);
        }

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }

    [Test]
    public async Task CopyAsync_SourceItemVanishes_IsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new FaultyStore(await SeedAsync(ct), hideGet: true);

        var report = await AssetMigrator.CopyAsync(source, new InMemoryAssetStore(), false, ct);

        _ = await Assert.That(report.Copied).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches).Contains("media/a.txt");
    }

    [Test]
    public async Task CopyAsync_ReadBackDiffers_IsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = new FaultyStore(new InMemoryAssetStore(), corruptSave: true);

        var report = await AssetMigrator.CopyAsync(await SeedAsync(ct), target, false, ct);

        _ = await Assert.That(report.Verified).IsFalse();
        _ = await Assert.That(report.Mismatches).Contains("media/a.txt");
    }

    [Test]
    public async Task CopyAsync_TargetDropsItems_ReportsCountMismatch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var target = new FaultyStore(new InMemoryAssetStore(), dropSave: true);

        var report = await AssetMigrator.CopyAsync(await SeedAsync(ct), target, false, ct);

        _ = await Assert.That(report.Mismatches).Contains("(count)");
        _ = await Assert.That(report.Mismatches).Contains("media/b.txt");
    }

    [Test]
    public async Task CopyAsync_SameBytesOtherType_IsMismatch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryAssetStore();
        await AddAsync(target, "media/a.txt", "alpha", "text/html", ct);

        var report = await AssetMigrator.CopyAsync(source, target, false, ct);

        _ = await Assert.That(report.Mismatches).Contains("media/a.txt");
        _ = await Assert.That(report.Skipped).IsEqualTo(0);
    }

    [Test]
    public async Task CopyAsync_InvalidArguments_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await AssetMigrator.CopyAsync(null!, store, false, ct)
        );
        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await AssetMigrator.CopyAsync(store, null!, false, ct)
        );
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await AssetMigrator.CopyAsync(store, store, false, cts.Token)
        );
    }
}
