namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using System.Collections;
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

    private sealed class ReadOnlyOnly(Dictionary<string, object?> inner) : IReadOnlyDictionary<string, object?>
    {
        public object? this[string key] => inner[key];

        public IEnumerable<string> Keys => inner.Keys;

        public IEnumerable<object?> Values => inner.Values;

        public int Count => inner.Count;

        public bool ContainsKey(string key) => inner.ContainsKey(key);

        public bool TryGetValue(string key, out object? value) => inner.TryGetValue(key, out value);

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => inner.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class FaultyStore(InMemoryContentStore inner, Func<ContentItem, ContentItem?> onSave) : IContentStore
    {
        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => inner.GetAsync(path, ct);

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            inner.QueryAsync(query, ct);

        public async ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            var changed = onSave(item);
            return changed is null ? item : await inner.SaveAsync(changed, expectedVersion, ct);
        }

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }

    [Test]
    public async Task CopyAsync_ReadBackDiffers_IsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, 1);
        var target = new FaultyStore(new InMemoryContentStore(), i => i with { Body = "corrupt" });

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], false, ct);

        _ = await Assert.That(report.Verified).IsFalse();
        _ = await Assert.That(report.Mismatches).Contains("docs/p0.md");
    }

    [Test]
    public async Task CopyAsync_TargetDropsItems_ReportsCountMismatch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct);
        var target = new FaultyStore(new InMemoryContentStore(), _ => null);

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], false, ct);

        _ = await Assert.That(report.TargetCount).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches).Contains("(count)");
        _ = await Assert.That(report.Mismatches).Contains("docs/p1.md");
    }

    [Test]
    public async Task CopyAsync_DryRunWithMissingItems_HasNoCountMismatch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var report = await ContentMigrator.CopyAsync(
            await SeedAsync(ct),
            new InMemoryContentStore(),
            ["docs"],
            true,
            ct
        );

        _ = await Assert.That(report.Mismatches).IsEmpty();
    }

    [Test]
    public async Task CopyAsync_InvalidArguments_Throw(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await ContentMigrator.CopyAsync(null!, store, [], false, ct)
        );
        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await ContentMigrator.CopyAsync(store, null!, [], false, ct)
        );
        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await ContentMigrator.CopyAsync(store, store, null!, false, ct)
        );
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => ContentMigrator.Hash(null!), ct));
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await ContentMigrator.CopyAsync(store, store, [], false, cts.Token)
        );
    }

    [Test]
    public async Task Hash_CoversAllMetadataValueKinds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var stamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2));
        var item = Item("docs/m.md") with
        {
            Date = stamp,
            Metadata = new Dictionary<string, object?>
            {
                ["null"] = null,
                ["text"] = "a\"b\\c",
                ["flag"] = false,
                ["offset"] = stamp,
                ["utc"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                ["nested"] = new Dictionary<string, object?> { ["k"] = 1 },
                ["readonly"] = new ReadOnlyOnly(new Dictionary<string, object?> { ["k"] = 1 }),
                ["plain"] = new object(),
            },
        };
        var other = item with { Metadata = new Dictionary<string, object?>(item.Metadata!) { ["flag"] = true } };

        _ = await Assert.That(ContentMigrator.Hash(item)).IsEqualTo(ContentMigrator.Hash(item with { }));
        _ = await Assert.That(ContentMigrator.Hash(other)).IsNotEqualTo(ContentMigrator.Hash(item));
    }
}
