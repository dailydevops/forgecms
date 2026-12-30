namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

public class ContentRevisionTests
{
    private static readonly ContentPath Path = new("docs/a.md");
    private static readonly DateTimeOffset Utc = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static ContentItem Item(string path = "docs/a.md") =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = "T",
        };

    [Test]
    public async Task Revision_Valid_KeepsValues()
    {
        var item = Item() with { LastModifiedById = "user-1" };

        var revision = new ContentRevision("r1", Path, item, Utc, "user-1");

        _ = await Assert.That(revision.Id).IsEqualTo("r1");
        _ = await Assert.That(revision.Path).IsEqualTo(Path);
        _ = await Assert.That(revision.Item).IsEqualTo(item);
        _ = await Assert.That(revision.CreatedAt).IsEqualTo(Utc);
        _ = await Assert.That(revision.AuthorId).IsEqualTo("user-1");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task Revision_BlankId_Throws(string? id)
    {
        _ = await Assert.That(() => new ContentRevision(id!, Path, Item(), Utc, null)).Throws<ArgumentException>();
        _ = await Assert.That(() => new ContentRevisionSummary(id!, Path, Utc, null)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Revision_NullItem_Throws() =>
        _ = await Assert.That(() => new ContentRevision("r1", Path, null!, Utc, null)).Throws<ArgumentNullException>();

    [Test]
    public async Task Revision_NonUtcCreatedAt_Throws()
    {
        var local = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(2));

        _ = await Assert.That(() => new ContentRevision("r1", Path, Item(), local, null)).Throws<ArgumentException>();
        _ = await Assert.That(() => new ContentRevisionSummary("r1", Path, local, null)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Revision_PathDiffersFromItem_Throws() =>
        _ = await Assert
            .That(() => new ContentRevision("r1", Path, Item("docs/b.md"), Utc, null))
            .Throws<ArgumentException>();

    [Test]
    public async Task Summary_Valid_KeepsValues()
    {
        var summary = new ContentRevisionSummary("r1", Path, Utc, null);

        _ = await Assert.That(summary.Id).IsEqualTo("r1");
        _ = await Assert.That(summary.Path).IsEqualTo(Path);
        _ = await Assert.That(summary.CreatedAt).IsEqualTo(Utc);
        _ = await Assert.That(summary.AuthorId).IsNull();
    }

    [Test]
    public async Task ContentItem_LastModifiedById_DefaultsToNull() =>
        _ = await Assert.That(Item().LastModifiedById).IsNull();
}
