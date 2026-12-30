namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

public sealed class ContentMigratorTests
{
    private static ContentItem Item(string path, string body = "Body", bool draft = false) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "Title " + path,
            Draft = draft,
            Body = body,
            Metadata = new Dictionary<string, object?>
            {
                ["b"] = 2,
                ["a"] = new List<object?> { "x", true },
            },
        };

    private static async Task<InMemoryContentStore> SeedAsync(CancellationToken ct, int count = 3)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        for (var i = 0; i < count; i++)
        {
            _ = await store.SaveAsync(Item($"docs/p{i}.md", draft: i == 0), null, ct);
        }

        return store;
    }

    [Test]
    public async Task CopyAsync_CopiesAllItemsIncludingDrafts_AndVerifies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, 150);
        var target = new InMemoryContentStore();

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], dryRun: false, ct);

        _ = await Assert.That(report.SourceCount).IsEqualTo(150);
        _ = await Assert.That(report.Copied).IsEqualTo(150);
        _ = await Assert.That(report.TargetCount).IsEqualTo(150);
        _ = await Assert.That(report.Verified).IsTrue();
        var copy = await target.GetAsync(new ContentPath("docs/p0.md"), ct);
        _ = await Assert.That(copy!.Draft).IsTrue();
    }

    [Test]
    public async Task CopyAsync_DryRun_WritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryContentStore();

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], dryRun: true, ct);

        _ = await Assert.That(report.DryRun).IsTrue();
        _ = await Assert.That(report.Copied).IsEqualTo(3);
        _ = await Assert.That(report.TargetCount).IsEqualTo(0);
        _ = await Assert.That(await target.GetAsync(new ContentPath("docs/p1.md"), ct)).IsNull();
    }

    [Test]
    public async Task CopyAsync_IdenticalItemInTarget_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryContentStore();
        _ = await ContentMigrator.CopyAsync(source, target, ["docs"], false, ct);

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], false, ct);

        _ = await Assert.That(report.Copied).IsEqualTo(0);
        _ = await Assert.That(report.Skipped).IsEqualTo(3);
        _ = await Assert.That(report.Verified).IsTrue();
    }

    [Test]
    public async Task CopyAsync_DifferingItemInTarget_IsReportedAndNotOverwritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new InMemoryContentStore();
        _ = await target.SaveAsync(Item("docs/p1.md", body: "other"), null, ct);

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], false, ct);

        _ = await Assert.That(report.Verified).IsFalse();
        _ = await Assert.That(report.Mismatches).Contains("docs/p1.md");
        _ = await Assert.That((await target.GetAsync(new ContentPath("docs/p1.md"), ct))!.Body).IsEqualTo("other");
    }

    [Test]
    public async Task Hash_IgnoresVersionAndMetadataOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = Item("docs/a.md");
        var other = item with
        {
            Version = new ContentVersion("v2"),
            Metadata = new Dictionary<string, object?>
            {
                ["a"] = new List<object?> { "x", true },
                ["b"] = 2L,
            },
        };

        _ = await Assert.That(ContentMigrator.Hash(other)).IsEqualTo(ContentMigrator.Hash(item));
        _ = await Assert.That(ContentMigrator.Hash(item with { Body = "x" })).IsNotEqualTo(ContentMigrator.Hash(item));
    }
}
