namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;

public class AssetContractsTests
{
    [Test]
    [Arguments("")]
    [Arguments("/a.png")]
    [Arguments("a/../b.png")]
    [Arguments("..")]
    [Arguments(".")]
    [Arguments("a/./b.png")]
    [Arguments("a\\b.png")]
    [Arguments("a//b.png")]
    [Arguments("a/")]
    public async Task AssetPath_InvalidValue_Throws(string value)
    {
        _ = await Assert.That(() => new AssetPath(value)).Throws<InvalidAssetPathException>();
        _ = await Assert.That(AssetPath.TryCreate(value, out var path)).IsFalse();
        _ = await Assert.That(path).IsEqualTo(default(AssetPath));
    }

    [Test]
    public async Task AssetPath_Null_Throws()
    {
        _ = await Assert.That(() => new AssetPath(null!)).Throws<InvalidAssetPathException>();
        _ = await Assert.That(AssetPath.TryCreate(null, out _)).IsFalse();
    }

    [Test]
    public async Task AssetPath_Valid_KeepsValueAndComparesOrdinal()
    {
        _ = await Assert.That(AssetPath.TryCreate("media/logo.png", out var path)).IsTrue();
        _ = await Assert.That(path.Value).IsEqualTo("media/logo.png");
        _ = await Assert.That(path.ToString()).IsEqualTo("media/logo.png");
        _ = await Assert.That(path).IsEqualTo(new AssetPath("media/logo.png"));
        _ = await Assert.That(path).IsNotEqualTo(new AssetPath("media/LOGO.png"));
        _ = await Assert.That(default(AssetPath).ToString()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AssetVersion_Invalid_Throws()
    {
        _ = await Assert.That(() => new AssetVersion("")).Throws<ArgumentException>();
        _ = await Assert.That(() => new AssetVersion(" ")).Throws<ArgumentException>();
        _ = await Assert.That(() => new AssetVersion(null!)).Throws<ArgumentException>();
    }

    [Test]
    public async Task AssetVersion_Valid_KeepsValue()
    {
        _ = await Assert.That(new AssetVersion("v1").Value).IsEqualTo("v1");
        _ = await Assert.That(new AssetVersion("v1").ToString()).IsEqualTo("v1");
        _ = await Assert.That(new AssetVersion("abc")).IsNotEqualTo(new AssetVersion("ABC"));
        _ = await Assert.That(default(AssetVersion).ToString()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AssetId_New_IsNotEmpty() => _ = await Assert.That(AssetId.New().IsEmpty).IsFalse();

    [Test]
    public async Task AssetQuery_Defaults()
    {
        var query = new AssetQuery(20);
        _ = await Assert.That(query.PathPrefix).IsNull();
        _ = await Assert.That(query.ContentType).IsNull();
        _ = await Assert.That(query.Page).IsEqualTo(1);
        _ = await Assert.That(query.PageSize).IsEqualTo(20);
    }

    [Test]
    public async Task AssetQuery_ExplicitValues_AreKept()
    {
        var query = new AssetQuery(5, "media/", "image/png", 3);
        _ = await Assert.That(query.PathPrefix).IsEqualTo("media/");
        _ = await Assert.That(query.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(query.Page).IsEqualTo(3);
        _ = await Assert.That(query.PageSize).IsEqualTo(5);
    }

    [Test]
    public async Task AssetQuery_InvalidPaging_Throws()
    {
        _ = await Assert.That(() => new AssetQuery(10, Page: 0)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => new AssetQuery(0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task AssetInfo_HoldsFields()
    {
        var id = AssetId.New();
        var modified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var info = new AssetInfo
        {
            Id = id,
            Path = new AssetPath("media/a.png"),
            ContentType = "image/png",
            Length = 42,
            Version = new AssetVersion("v1"),
            LastModified = modified,
        };
        _ = await Assert.That(info.Id).IsEqualTo(id);
        _ = await Assert.That(info.Path.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(info.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(info.Length).IsEqualTo(42L);
        _ = await Assert.That(info.Version.Value).IsEqualTo("v1");
        _ = await Assert.That(info.LastModified).IsEqualTo(modified);
    }

    [Test]
    public async Task AssetHandle_OpensStream(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var info = new AssetInfo
        {
            Id = AssetId.New(),
            Path = new AssetPath("a.bin"),
            ContentType = "application/octet-stream",
            Length = 1,
            Version = new AssetVersion("v"),
            LastModified = DateTimeOffset.UnixEpoch,
        };
        var handle = new AssetHandle(info, _ => ValueTask.FromResult<Stream>(new MemoryStream([7])));
        await using var stream = await handle.OpenReadAsync(ct);
        _ = await Assert.That(handle.Info).IsEqualTo(info);
        _ = await Assert.That(stream.ReadByte()).IsEqualTo(7);
    }

    [Test]
    public async Task Exceptions_CarryContextAndMessages()
    {
        var path = new AssetPath("a.png");
        var inner = new InvalidOperationException("inner");

        _ = await Assert.That(new AssetConflictException(path).Path).IsEqualTo(path);
        _ = await Assert
            .That(new AssetConflictException(path).Message)
            .IsEqualTo("The asset 'a.png' was modified since it was read.");
        _ = await Assert.That(new AssetConflictException().Path).IsEqualTo(default(AssetPath));
        _ = await Assert.That(new AssetConflictException("m").Message).IsEqualTo("m");
        _ = await Assert.That(new AssetConflictException("m", inner).InnerException).IsSameReferenceAs(inner);

        _ = await Assert.That(new AssetNotFoundException(path).Path).IsEqualTo(path);
        _ = await Assert.That(new AssetNotFoundException(path).Message).IsEqualTo("The asset 'a.png' does not exist.");
        _ = await Assert.That(new AssetNotFoundException().Path).IsEqualTo(default(AssetPath));
        _ = await Assert.That(new AssetNotFoundException("m").Message).IsEqualTo("m");
        _ = await Assert.That(new AssetNotFoundException("m", inner).InnerException).IsSameReferenceAs(inner);

        _ = await Assert.That(new InvalidAssetPathException("x", "bad").Value).IsEqualTo("x");
        _ = await Assert
            .That(new InvalidAssetPathException("x", "bad").Message)
            .IsEqualTo("'x' is not a valid asset path. bad");
        _ = await Assert
            .That(new InvalidAssetPathException("x", reason: null).Message)
            .IsEqualTo("'x' is not a valid asset path.");
        _ = await Assert.That(new InvalidAssetPathException().Value).IsNull();
        _ = await Assert.That(new InvalidAssetPathException("m", inner).InnerException).IsSameReferenceAs(inner);
    }
}
