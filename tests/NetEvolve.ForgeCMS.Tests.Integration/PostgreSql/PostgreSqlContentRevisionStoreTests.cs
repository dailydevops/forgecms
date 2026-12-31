namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

/// <summary>Runs the <see cref="IContentRevisionStore"/> contract against <see cref="PostgreSqlContentStore"/> on a PostgreSQL container.</summary>
[InheritsTests]
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlContentRevisionStoreTests(PostgreSqlFixture postgres) : ContentRevisionStoreContractTests
{
    /// <inheritdoc/>
    protected override (IContentStore Content, IContentRevisionStore Revisions) Create(int maxRevisions)
    {
        using var command = postgres.Content.CreateCommand("TRUNCATE content_item, content_revision");
        _ = command.ExecuteNonQuery();
        var store = new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { MaxRevisions = maxRevisions }
        );
        return (store, store);
    }

    [Test]
    public async Task Constructor_RetentionBelowOne_IsRejected(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => new PostgreSqlContentStore(postgres.Content, new PostgreSqlContentOptions { MaxRevisions = 0 }))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task DefaultRetention_IsTwenty(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await Assert.That(new PostgreSqlContentOptions().MaxRevisions).IsEqualTo(20);
    }

    [Test]
    public async Task Save_SnapshotKeepsTheStoredItemFields(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (content, revisions) = Create(5);
        var path = new ContentPath("docs/a.md");
        var saved = await content.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "docs",
                Path = path,
                Title = "T",
                Draft = true,
                Order = 3,
                OwnerId = "owner-1",
                LastModifiedById = "user-1",
                Metadata = new Dictionary<string, object?> { ["tags"] = new List<object?> { "x" } },
                Date = new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero),
                Body = "b",
            },
            null,
            default
        );
        var summary = (await revisions.ListAsync(path, 1, 10, default)).Items[0];

        var revision = (await revisions.GetAsync(path, summary.Id, default))!;

        _ = await Assert.That(revision.Item.Id).IsEqualTo(saved.Id);
        _ = await Assert.That(revision.Item.Draft).IsTrue();
        _ = await Assert.That(revision.Item.Order).IsEqualTo(3);
        _ = await Assert.That(revision.Item.OwnerId).IsEqualTo("owner-1");
        _ = await Assert.That(revision.Item.LastModifiedById).IsEqualTo("user-1");
        _ = await Assert.That(revision.Item.Date).IsEqualTo(saved.Date);
        _ = await Assert.That(revision.Item.Metadata.ContainsKey("tags")).IsTrue();
    }
}
