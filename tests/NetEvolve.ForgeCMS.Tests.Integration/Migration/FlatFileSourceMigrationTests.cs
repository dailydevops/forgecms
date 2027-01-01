namespace NetEvolve.ForgeCMS.Tests.Integration.Migration;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>
/// Migration from a real flat-file store, whose queries return items without a body. Bodies are compared through
/// <see cref="IContentStore.GetAsync"/>.
/// </summary>
public sealed class FlatFileSourceMigrationTests
{
    private static readonly string[] Collections = ["docs"];
    private static readonly ContentPath Start = new("docs/start.md");

    private static FlatFileFixture Seed()
    {
        var files = new FlatFileFixture();
        files.Write("docs/start.md", "---\ntitle: Start\n---\nHello body\n");
        return files;
    }

    [Test]
    public async Task CopyAsync_CopiesTheBody_AndARepeatSkips(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var files = Seed();
        var target = new InMemoryContentStore();

        var first = await ContentMigrator.CopyAsync(files.Store, target, Collections, dryRun: false, ct);
        var copy = await target.GetAsync(Start, ct);
        var second = await ContentMigrator.CopyAsync(files.Store, target, Collections, dryRun: false, ct);

        _ = await Assert.That(copy!.Body).IsEqualTo((await files.Store.GetAsync(Start, ct))!.Body);
        _ = await Assert.That(copy.Body).Contains("Hello body");
        _ = await Assert.That(first.Verified).IsTrue();
        _ = await Assert.That(second.Skipped).IsEqualTo(1);
        _ = await Assert.That(second.Copied).IsEqualTo(0);
        _ = await Assert.That(second.Verified).IsTrue();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CopyAsync_TargetWithoutBody_IsAMismatch(bool dryRun, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var files = Seed();
        var target = new InMemoryContentStore();
        var listed = (await files.Store.QueryAsync(new ContentQuery("docs", 10), ct)).Items[0];
        _ = await target.SaveAsync(listed with { Version = null }, null, ct);

        var report = await ContentMigrator.CopyAsync(files.Store, target, Collections, dryRun, ct);

        _ = await Assert.That(report.Skipped).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches).Contains("docs/start.md");
        _ = await Assert.That(report.Verified).IsFalse();
    }

    [Test]
    public async Task CopyAsync_SourceFileGoneSinceIndexing_IsAMismatchAndNotWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var files = Seed();
        var source = files.Store;
        File.Delete(Path.Combine(files.Root, "docs/start.md"));
        var target = new InMemoryContentStore();

        var report = await ContentMigrator.CopyAsync(source, target, Collections, dryRun: false, ct);

        _ = await Assert.That(report.Copied).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches).Contains("docs/start.md");
        _ = await Assert.That(await target.GetAsync(Start, ct)).IsNull();
    }
}
