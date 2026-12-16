namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

public class ContentContractsTests
{
    [Test]
    [Arguments("")]
    [Arguments("/a")]
    [Arguments("a/../b")]
    [Arguments("..")]
    [Arguments("a\\b")]
    [Arguments("a//b")]
    [Arguments("a/")]
    public async Task ContentPath_InvalidValue_Throws(string value)
    {
        _ = await Assert.That(() => new ContentPath(value)).Throws<InvalidContentPathException>();
        _ = await Assert.That(ContentPath.TryCreate(value, out _)).IsFalse();
    }

    [Test]
    public async Task ContentPath_Null_Throws()
    {
        _ = await Assert.That(() => new ContentPath(null!)).Throws<InvalidContentPathException>();
        _ = await Assert.That(ContentPath.TryCreate(null, out _)).IsFalse();
    }

    [Test]
    public async Task ContentPath_Valid_KeepsValue()
    {
        _ = await Assert.That(ContentPath.TryCreate("docs/getting-started/index.md", out var path)).IsTrue();
        _ = await Assert.That(path.Value).IsEqualTo("docs/getting-started/index.md");
        _ = await Assert.That(path.ToString()).IsEqualTo("docs/getting-started/index.md");
    }

    [Test]
    public async Task ContentPath_Equality_IsOrdinalCaseSensitive()
    {
        _ = await Assert.That(new ContentPath("a/b.md")).IsEqualTo(new ContentPath("a/b.md"));
        _ = await Assert.That(new ContentPath("a/b.md")).IsNotEqualTo(new ContentPath("A/B.md"));
        _ = await Assert
            .That(new ContentPath("a/b.md").GetHashCode())
            .IsEqualTo(new ContentPath("a/b.md").GetHashCode());
    }

    [Test]
    public async Task ContentVersion_Empty_Throws()
    {
        _ = await Assert.That(() => new ContentVersion("")).Throws<ArgumentException>();
        _ = await Assert.That(() => new ContentVersion(" ")).Throws<ArgumentException>();
        _ = await Assert.That(() => new ContentVersion(null!)).Throws<ArgumentException>();
    }

    [Test]
    public async Task ContentVersion_Equality_IsOrdinal()
    {
        _ = await Assert.That(new ContentVersion("abc")).IsEqualTo(new ContentVersion("abc"));
        _ = await Assert.That(new ContentVersion("abc")).IsNotEqualTo(new ContentVersion("ABC"));
        _ = await Assert.That(new ContentVersion("abc").Value).IsEqualTo("abc");
    }

    [Test]
    public async Task ContentId_New_IsNotEmptyAndEqualByValue()
    {
        var id = ContentId.New();
        _ = await Assert.That(id.IsEmpty).IsFalse();
        _ = await Assert.That(new ContentId(id.Value)).IsEqualTo(id);
    }

    [Test]
    [Arguments(0, 10)]
    [Arguments(1, 0)]
    [Arguments(-1, 10)]
    public async Task PagedResult_InvalidPaging_Throws(int page, int pageSize) =>
        _ = await Assert.That(() => new PagedResult<int>([], 0, page, pageSize)).Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task PagedResult_NegativeTotal_Throws() =>
        _ = await Assert.That(() => new PagedResult<int>([], -1, 1, 10)).Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task PagedResult_Valid_KeepsValues()
    {
        var result = new PagedResult<int>([1, 2], 5, 2, 2);
        _ = await Assert.That(result.Items).IsEquivalentTo([1, 2]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(5);
        _ = await Assert.That(result.Page).IsEqualTo(2);
        _ = await Assert.That(result.PageSize).IsEqualTo(2);
    }

    [Test]
    public async Task ContentQuery_Defaults()
    {
        var query = new ContentQuery("posts");
        _ = await Assert.That(query.Collection).IsEqualTo("posts");
        _ = await Assert.That(query.IncludeDrafts).IsFalse();
        _ = await Assert.That(query.Page).IsEqualTo(1);
        _ = await Assert.That(query.PageSize).IsGreaterThan(0);
        _ = await Assert.That(query.Sort).IsEqualTo(new ContentSort(ContentSortField.Order, SortDirection.Ascending));
    }

    [Test]
    public async Task ContentQuery_InvalidPaging_Throws()
    {
        _ = await Assert.That(() => new ContentQuery("posts", Page: 0)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => new ContentQuery("posts", PageSize: 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ContentItem_HoldsFields()
    {
        var id = ContentId.New();
        var item = new ContentItem
        {
            Id = id,
            Collection = "posts",
            Path = new ContentPath("posts/a.md"),
            Title = "A",
            Body = "text",
            Metadata = new Dictionary<string, object?> { ["k"] = 1 },
        };
        _ = await Assert.That(item.Id).IsEqualTo(id);
        _ = await Assert.That(item.Draft).IsFalse();
        _ = await Assert.That(item.Date).IsNull();
        _ = await Assert.That(item.Order).IsNull();
        _ = await Assert.That(item.Version).IsNull();
        _ = await Assert.That(item.Metadata["k"]).IsEqualTo(1);
    }

    [Test]
    public async Task Exceptions_CarryContext()
    {
        var path = new ContentPath("a.md");
        _ = await Assert.That(new ContentConflictException(path).Path).IsEqualTo(path);
        _ = await Assert.That(new ContentNotFoundException(path).Path).IsEqualTo(path);
        _ = await Assert.That(new InvalidContentPathException("x", "bad").Value).IsEqualTo("x");
    }
}
