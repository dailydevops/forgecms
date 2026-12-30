namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.PostgreSql.Content;

/// <summary>Behavior of <see cref="PostgreSqlContentStore"/> beyond the shared contract: the <c>jsonb</c> metadata.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlContentStoreMetadataTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task Save_Metadata_RoundTripsScalarsListsAndMaps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new PostgreSqlContentStore(postgres.Content);
        var path = new ContentPath($"docs/meta-{Guid.NewGuid():N}.md");
        var metadata = new Dictionary<string, object?>
        {
            ["text"] = "hello",
            ["count"] = 3,
            ["flag"] = true,
            ["nothing"] = null,
            ["tags"] = new List<object?> { "a", "b" },
            ["nested"] = new Dictionary<string, object?> { ["k"] = "v" },
        };
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = path,
            Title = "Meta",
            Metadata = metadata,
        };

        _ = await store.SaveAsync(item, null, cancellationToken);
        var loaded = await store.GetAsync(path, cancellationToken);

        _ = await Assert.That(loaded).IsNotNull();
        var map = loaded!.Metadata;
        _ = await Assert.That(map["text"]).IsEqualTo("hello");
        _ = await Assert.That((long)map["count"]!).IsEqualTo(3L);
        _ = await Assert.That(map["flag"]).IsTrue();
        _ = await Assert.That(map["nothing"]).IsNull();
        _ = await Assert.That(((IEnumerable<object?>)map["tags"]!).Cast<string>().ToArray()).IsEquivalentTo(["a", "b"]);
        _ = await Assert.That(((IReadOnlyDictionary<string, object?>)map["nested"]!)["k"]).IsEqualTo("v");
    }

    [Test]
    public async Task Save_TextWithQuotesAndSqlFragments_IsStoredLiterally(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new PostgreSqlContentStore(postgres.Content);
        var path = new ContentPath($"docs/inject-{Guid.NewGuid():N}.md");
        const string title = "x'); DROP TABLE content_item; --";
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = path,
            Title = title,
            Body = title,
        };

        _ = await store.SaveAsync(item, null, cancellationToken);
        var loaded = await store.GetAsync(path, cancellationToken);

        _ = await Assert.That(loaded!.Title).IsEqualTo(title);
        _ = await Assert.That(loaded.Body).IsEqualTo(title);
    }
}
