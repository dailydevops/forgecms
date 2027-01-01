namespace NetEvolve.ForgeCMS.Tests.Integration.Migration;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

/// <summary>Flat file to PostgreSQL to flat file keeps content and assets identical.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class MigrationRoundTripTests(PostgreSqlFixture postgres)
{
    private static readonly string[] Collections = ["docs", "blog"];

    [Test]
    public async Task ContentRoundTrip_FlatFileToPostgreSqlToFlatFile_IsIdentical(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using (var truncate = postgres.Content.CreateCommand("TRUNCATE content_item"))
        {
            _ = await truncate.ExecuteNonQueryAsync(ct);
        }

        using var first = new FlatFileFixture();
        using var second = new FlatFileFixture();
        first.Write(
            "docs/guide/start.md",
            "---\ntitle: Start\norder: 2\ntags:\n  - one\n  - two\nflag: true\n---\nHello body\n"
        );
        first.Write("docs/draft.md", "---\ntitle: Draft\ndraft: true\n---\nSecret\n");
        first.Write("blog/2030-01-02-news.md", "---\ntitle: News\ndate: 2030-01-02\n---\nNews body\n");
        var flatA = first.Store;
        var pg = new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { SlugCollections = ["blog"] }
        );
        var flatB = second.Store;

        var toPg = await ContentMigrator.CopyAsync(flatA, pg, Collections, dryRun: false, ct);
        var toFlat = await ContentMigrator.CopyAsync(pg, flatB, Collections, dryRun: false, ct);

        _ = await Assert.That(toPg.SourceCount).IsEqualTo(3);
        _ = await Assert.That(toPg.Verified).IsTrue();
        _ = await Assert.That(toFlat.Copied).IsEqualTo(3);
        _ = await Assert.That(toFlat.Verified).IsTrue();
        foreach (var collection in Collections)
        {
            var query = new ContentQuery(collection, 100, IncludeDrafts: true);
            var original = await ReadFullAsync(flatA, query, ct);
            var restored = await ReadFullAsync(flatB, query, ct);
            _ = await Assert.That(original.All(i => i.Body.Length > 0)).IsTrue();
            _ = await Assert
                .That(restored.Select(i => i.Body).ToArray())
                .IsEquivalentTo(original.Select(i => i.Body).ToArray());
            _ = await Assert
                .That(restored.Select(ContentMigrator.Hash).ToArray())
                .IsEquivalentTo(original.Select(ContentMigrator.Hash).ToArray());
        }
    }

    // A flat-file query returns no bodies, so every item is read on its own.
    private static async Task<List<ContentItem>> ReadFullAsync(
        FlatFileContentStore store,
        ContentQuery query,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var items = new List<ContentItem>();
        foreach (var listed in (await store.QueryAsync(query, ct)).Items)
        {
            items.Add((await store.GetAsync(listed.Path, ct))!);
        }

        return items;
    }

    [Test]
    public async Task AssetRoundTrip_FlatFileToInMemoryToFlatFile_IsIdentical(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var first = new FlatFileFixture();
        using var second = new FlatFileFixture();
        var flatA = first.Services.GetRequiredService<IAssetStore>();
        var flatB = second.Services.GetRequiredService<IAssetStore>();
        var middle = new InMemoryAssetStore();
        using (var png = new MemoryStream([1, 2, 3, 4, 5, 0, 255]))
        {
            _ = await flatA.SaveAsync(new AssetPath("media/a.png"), png, "image/png", null, ct);
        }

        using (var txt = new MemoryStream("synthetic"u8.ToArray()))
        {
            _ = await flatA.SaveAsync(new AssetPath("media/sub/b.txt"), txt, "text/plain", null, ct);
        }

        var there = await AssetMigrator.CopyAsync(flatA, middle, dryRun: false, ct);
        var back = await AssetMigrator.CopyAsync(middle, flatB, dryRun: false, ct);

        _ = await Assert.That(there.Verified).IsTrue();
        _ = await Assert.That(back.Copied).IsEqualTo(2);
        _ = await Assert.That(back.Verified).IsTrue();
        _ = await Assert.That(back.TargetCount).IsEqualTo(2);
    }
}
