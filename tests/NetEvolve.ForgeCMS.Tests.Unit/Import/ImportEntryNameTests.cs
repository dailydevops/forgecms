namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using NetEvolve.ForgeCMS.Abstractions.Import;

public class ImportEntryNameTests
{
    [Test]
    [Arguments("a.md")]
    [Arguments("content/blog/a post.md")]
    [Arguments("wp-content/uploads/2024/01/ä.png")]
    [Arguments("..a/b..md")]
    public async Task OrdinaryRelativeNames_AreSafe(string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(ImportEntryName.IsSafe(name)).IsTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("/etc/passwd")]
    [Arguments("..")]
    [Arguments("../x.md")]
    [Arguments("a/../../x.md")]
    [Arguments("a/..")]
    [Arguments("./a.md")]
    [Arguments("a//b.md")]
    [Arguments("a/")]
    [Arguments("..\\x.md")]
    [Arguments("a\\b.md")]
    [Arguments("\\\\server\\share")]
    [Arguments("C:/x.md")]
    [Arguments("C:x.md")]
    [Arguments("a/b:stream")]
    [Arguments("a\0b")]
    [Arguments("a\nb")]
    public async Task UnsafeNames_AreRefused(string? name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(ImportEntryName.IsSafe(name)).IsFalse();
    }

    [Test]
    public async Task Length_IsCappedAt400(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(ImportEntryName.IsSafe(new string('a', 400))).IsTrue();
        _ = await Assert.That(ImportEntryName.IsSafe(new string('a', 401))).IsFalse();
    }
}
