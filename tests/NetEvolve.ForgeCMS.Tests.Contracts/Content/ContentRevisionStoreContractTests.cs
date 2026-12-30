namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Contract every <see cref="IContentRevisionStore"/> implementation must pass together with its
/// <see cref="IContentStore"/>. Derive a concrete test class and override <see cref="Create"/>; TUnit runs the inherited tests.
/// </summary>
public abstract class ContentRevisionStoreContractTests
{
    private const int Limit = 3;
    private static readonly ContentPath Path = new("docs/a.md");

    /// <summary>Creates a fresh, empty store pair; the revision store sees every save and delete of the content store.</summary>
    /// <param name="maxRevisions">The retention limit per item the pair must apply.</param>
    /// <returns>The content store and its revision store.</returns>
    protected abstract (IContentStore Content, IContentRevisionStore Revisions) Create(int maxRevisions);

    [Test]
    public async Task List_WithoutRevisions_IsEmpty()
    {
        var (_, revisions) = Create(Limit);

        var page = await revisions.ListAsync(Path, 1, 10, default);

        _ = await Assert.That(page.Items).IsEmpty();
        _ = await Assert.That(page.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Save_CreatesOneRevisionPerSave_NewestFirst()
    {
        var (content, revisions) = Create(10);
        var first = await content.SaveAsync(Item("one"), null, default);
        var second = await content.SaveAsync(first with { Title = "two" }, first.Version, default);

        var page = await revisions.ListAsync(Path, 1, 10, default);

        _ = await Assert.That(page.TotalCount).IsEqualTo(2);
        var titles = new List<string>();
        foreach (var summary in page.Items)
        {
            titles.Add((await revisions.GetAsync(Path, summary.Id, default))!.Item.Title);
        }

        _ = await Assert.That(titles.SequenceEqual(["two", "one"])).IsTrue();
        _ = await Assert.That(titles[0]).IsEqualTo(second.Title);
    }

    [Test]
    public async Task List_Paging_SplitsNewestFirst()
    {
        var (content, revisions) = Create(10);
        var item = await content.SaveAsync(Item("v1"), null, default);
        item = await content.SaveAsync(item with { Title = "v2" }, item.Version, default);
        _ = await content.SaveAsync(item with { Title = "v3" }, item.Version, default);

        var first = await revisions.ListAsync(Path, 1, 2, default);
        var second = await revisions.ListAsync(Path, 2, 2, default);
        var beyond = await revisions.ListAsync(Path, 3, 2, default);

        _ = await Assert.That(first.Items.Count).IsEqualTo(2);
        _ = await Assert.That(second.Items.Count).IsEqualTo(1);
        _ = await Assert.That(beyond.Items).IsEmpty();
        _ = await Assert.That(beyond.TotalCount).IsEqualTo(3);
        _ = await Assert.That((await revisions.GetAsync(Path, first.Items[0].Id, default))!.Item.Title).IsEqualTo("v3");
        _ = await Assert
            .That((await revisions.GetAsync(Path, second.Items[0].Id, default))!.Item.Title)
            .IsEqualTo("v1");
    }

    [Test]
    public async Task List_InvalidPaging_Throws()
    {
        var (_, revisions) = Create(Limit);

        _ = await Assert
            .That(async () => await revisions.ListAsync(Path, 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await revisions.ListAsync(Path, 1, 0, default))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Get_Existing_ReturnsFullSnapshotEqualToSavedItem()
    {
        var (content, revisions) = Create(Limit);
        var saved = await content.SaveAsync(
            Item("one") with
            {
                Body = "text",
                LastModifiedById = "user-1",
            },
            null,
            default
        );
        var summary = (await revisions.ListAsync(Path, 1, 10, default)).Items[0];

        var revision = await revisions.GetAsync(Path, summary.Id, default);

        _ = await Assert.That(revision).IsNotNull();
        _ = await Assert.That(revision!.Id).IsEqualTo(summary.Id);
        _ = await Assert.That(revision.Path).IsEqualTo(Path);
        _ = await Assert.That(revision.Item.Title).IsEqualTo("one");
        _ = await Assert.That(revision.Item.Body).IsEqualTo("text");
        _ = await Assert.That(revision.Item.Version).IsEqualTo(saved.Version);
        _ = await Assert.That(revision.CreatedAt.Offset).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task Get_Missing_ReturnsNull()
    {
        var (content, revisions) = Create(Limit);
        _ = await content.SaveAsync(Item("one"), null, default);

        _ = await Assert.That(await revisions.GetAsync(Path, "missing", default)).IsNull();
        _ = await Assert.That(await revisions.GetAsync(new ContentPath("docs/other.md"), "missing", default)).IsNull();
    }

    [Test]
    public async Task Save_CopiesLastModifiedByToAuthor()
    {
        var (content, revisions) = Create(Limit);
        _ = await content.SaveAsync(Item("one") with { LastModifiedById = "user-1" }, null, default);

        var summary = (await revisions.ListAsync(Path, 1, 10, default)).Items[0];

        _ = await Assert.That(summary.AuthorId).IsEqualTo("user-1");
    }

    [Test]
    public async Task Save_WithoutLastModifiedBy_HasNoAuthor()
    {
        var (content, revisions) = Create(Limit);
        _ = await content.SaveAsync(Item("one"), null, default);

        _ = await Assert.That((await revisions.ListAsync(Path, 1, 10, default)).Items[0].AuthorId).IsNull();
    }

    [Test]
    public async Task Save_BeyondRetention_RemovesOldest()
    {
        var (content, revisions) = Create(Limit);
        var item = await content.SaveAsync(Item("v1"), null, default);
        var firstId = (await revisions.ListAsync(Path, 1, 10, default)).Items[0].Id;
        for (var i = 2; i <= Limit + 1; i++)
        {
            item = await content.SaveAsync(item with { Title = $"v{i}" }, item.Version, default);
        }

        var page = await revisions.ListAsync(Path, 1, 10, default);

        _ = await Assert.That(page.TotalCount).IsEqualTo(Limit);
        _ = await Assert.That(await revisions.GetAsync(Path, firstId, default)).IsNull();
        _ = await Assert
            .That((await revisions.GetAsync(Path, page.Items[0].Id, default))!.Item.Title)
            .IsEqualTo($"v{Limit + 1}");
    }

    [Test]
    public async Task Save_Conflict_CreatesNoRevision()
    {
        var (content, revisions) = Create(Limit);
        var saved = await content.SaveAsync(Item("one"), null, default);
        var stale = new ContentVersion("stale");

        _ = await Assert
            .That(async () => await content.SaveAsync(saved with { Title = "x", Version = stale }, stale, default))
            .Throws<ContentConflictException>();

        _ = await Assert.That((await revisions.ListAsync(Path, 1, 10, default)).TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Delete_RemovesRevisions()
    {
        var (content, revisions) = Create(Limit);
        var saved = await content.SaveAsync(Item("one"), null, default);
        var id = (await revisions.ListAsync(Path, 1, 10, default)).Items[0].Id;

        await content.DeleteAsync(Path, saved.Version!.Value, default);

        _ = await Assert.That((await revisions.ListAsync(Path, 1, 10, default)).TotalCount).IsEqualTo(0);
        _ = await Assert.That(await revisions.GetAsync(Path, id, default)).IsNull();
    }

    private static ContentItem Item(string title) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = Path,
            Title = title,
        };
}
