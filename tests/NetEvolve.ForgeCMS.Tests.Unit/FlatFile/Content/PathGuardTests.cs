namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.FlatFile.Content;

public class PathGuardTests
{
    [Test]
    public async Task Resolve_RelativePath_ReturnsPathInsideRoot()
    {
        using var dir = new TempDirectory();
        var guard = new PathGuard(dir.Path);

        var full = guard.Resolve("docs/a.md");

        _ = await Assert.That(full).IsEqualTo(Path.Combine(guard.Root, "docs", "a.md"));
    }

    [Test]
    [Arguments("../x.md")]
    [Arguments("docs/../../x.md")]
    [Arguments("docs/./a.md")]
    [Arguments("/etc/passwd")]
    [Arguments("docs\\a.md")]
    [Arguments("docs//a.md")]
    [Arguments("")]
    [Arguments("..")]
    public async Task Resolve_TraversalOrAbsoluteOrMalformed_Throws(string relative)
    {
        using var dir = new TempDirectory();
        var guard = new PathGuard(dir.Path);

        _ = await Assert.That(() => guard.Resolve(relative)).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Resolve_NullPath_Throws()
    {
        using var dir = new TempDirectory();
        var guard = new PathGuard(dir.Path);

        _ = await Assert.That(() => guard.Resolve(null!)).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Resolve_AbsolutePathInsideRoot_Throws()
    {
        using var dir = new TempDirectory();
        var guard = new PathGuard(dir.Path);

        _ = await Assert
            .That(() => guard.Resolve(Path.Combine(guard.Root, "a.md")))
            .Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Resolve_FileSymlinkToOutside_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        using var outside = new TempDirectory();
        var target = Path.Combine(outside.Path, "secret.md");
        await File.WriteAllTextAsync(target, "secret", cancellationToken);
        _ = Directory.CreateDirectory(Path.Combine(dir.Path, "docs"));
        if (!TryLink(Path.Combine(dir.Path, "docs", "a.md"), target, directory: false))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var guard = new PathGuard(dir.Path);

        _ = await Assert.That(() => guard.Resolve("docs/a.md")).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Resolve_DirectorySymlinkToOutside_Throws()
    {
        using var dir = new TempDirectory();
        using var outside = new TempDirectory();
        if (!TryLink(Path.Combine(dir.Path, "docs"), outside.Path, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var guard = new PathGuard(dir.Path);

        _ = await Assert.That(() => guard.Resolve("docs/new/a.md")).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Resolve_SymlinkInsideRoot_Throws()
    {
        using var dir = new TempDirectory();
        _ = Directory.CreateDirectory(Path.Combine(dir.Path, "real"));
        if (!TryLink(Path.Combine(dir.Path, "alias"), Path.Combine(dir.Path, "real"), directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var guard = new PathGuard(dir.Path);

        _ = await Assert.That(() => guard.Resolve("alias/a.md")).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Constructor_RootIsSymlink_ResolvesOnceAndAllowsContent()
    {
        using var dir = new TempDirectory();
        using var real = new TempDirectory();
        var link = Path.Combine(dir.Path, "current");
        if (!TryLink(link, real.Path, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var guard = new PathGuard(link);

        _ = await Assert.That(guard.Root).IsEqualTo(Path.GetFullPath(real.Path).TrimEnd(Path.DirectorySeparatorChar));
        _ = await Assert.That(guard.Resolve("a.md")).IsEqualTo(Path.Combine(guard.Root, "a.md"));
    }

    [Test]
    public async Task IsLink_RegularFile_IsFalse(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var file = Path.Combine(dir.Path, "a.md");
        await File.WriteAllTextAsync(file, "x", cancellationToken);

        _ = await Assert.That(PathGuard.IsLink(new FileInfo(file))).IsFalse();
    }

    private static bool TryLink(string link, string target, bool directory)
    {
        try
        {
            _ = directory ? Directory.CreateSymbolicLink(link, target) : File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
