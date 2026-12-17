namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

public class ContentExceptionAndDefaultsTests
{
    [Test]
    public async Task ContentConflictException_Constructors_KeepMessageAndInner()
    {
        var inner = new InvalidOperationException("inner");
        _ = await Assert.That(new ContentConflictException("m").Message).IsEqualTo("m");
        var withInner = new ContentConflictException("m", inner);
        _ = await Assert.That(withInner.InnerException).IsSameReferenceAs(inner);
        _ = await Assert.That(new ContentConflictException().Path).IsEqualTo(default(ContentPath));
        _ = await Assert
            .That(new ContentConflictException(new ContentPath("a.md")).Message)
            .IsEqualTo("The content 'a.md' was modified since it was read.");
    }

    [Test]
    public async Task ContentNotFoundException_Constructors_KeepMessageAndInner()
    {
        var inner = new InvalidOperationException("inner");
        _ = await Assert.That(new ContentNotFoundException("m").Message).IsEqualTo("m");
        var withInner = new ContentNotFoundException("m", inner);
        _ = await Assert.That(withInner.InnerException).IsSameReferenceAs(inner);
        _ = await Assert.That(new ContentNotFoundException().Path).IsEqualTo(default(ContentPath));
        _ = await Assert
            .That(new ContentNotFoundException(new ContentPath("a.md")).Message)
            .IsEqualTo("The content 'a.md' does not exist.");
    }

    [Test]
    public async Task InvalidContentPathException_Constructors_KeepMessageAndInner()
    {
        var inner = new InvalidOperationException("inner");
        _ = await Assert.That(new InvalidContentPathException("m").Message).IsEqualTo("m");
        var withInner = new InvalidContentPathException("m", inner);
        _ = await Assert.That(withInner.InnerException).IsSameReferenceAs(inner);
        _ = await Assert.That(new InvalidContentPathException().Value).IsNull();
    }

    [Test]
    public async Task InvalidContentPathException_Reason_IsAppendedToMessage()
    {
        _ = await Assert
            .That(new InvalidContentPathException("x", reason: null).Message)
            .IsEqualTo("'x' is not a valid content path.");
        _ = await Assert
            .That(new InvalidContentPathException("x", "bad").Message)
            .IsEqualTo("'x' is not a valid content path. bad");
    }

    [Test]
    public async Task DefaultValueTypes_ToString_IsEmpty()
    {
        _ = await Assert.That(default(ContentPath).ToString()).IsEqualTo(string.Empty);
        _ = await Assert.That(default(ContentVersion).ToString()).IsEqualTo(string.Empty);
        _ = await Assert.That(new ContentVersion("v1").ToString()).IsEqualTo("v1");
    }

    [Test]
    [Arguments(".")]
    [Arguments("a/./b")]
    public async Task ContentPath_DotSegment_IsRejected(string value) =>
        _ = await Assert.That(ContentPath.TryCreate(value, out _)).IsFalse();

    [Test]
    public async Task ContentPath_TryCreate_Invalid_ReturnsDefault()
    {
        _ = await Assert.That(ContentPath.TryCreate("a//b", out var path)).IsFalse();
        _ = await Assert.That(path).IsEqualTo(default(ContentPath));
    }

    [Test]
    public async Task ContentQuery_ExplicitValues_AreKept()
    {
        var sort = new ContentSort(ContentSortField.Date, SortDirection.Descending);
        var query = new ContentQuery("posts", 5, IncludeDrafts: true, Sort: sort, Page: 3);
        _ = await Assert.That(query.IncludeDrafts).IsTrue();
        _ = await Assert.That(query.Sort).IsEqualTo(sort);
        _ = await Assert.That(query.Page).IsEqualTo(3);
        _ = await Assert.That(query.PageSize).IsEqualTo(5);
    }

    [Test]
    public async Task PagedResult_NullItems_Throws() =>
        _ = await Assert.That(() => new PagedResult<int>(null!, 0, 1, 1)).Throws<ArgumentNullException>();
}
