namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Export;

public class OutputPathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "forgecms-paths-root");

    [Test]
    [Arguments("/a/../b")]
    [Arguments("/a/./b")]
    [Arguments("/..")]
    [Arguments("/a\\b")]
    [Arguments("/a\u0001b")]
    [Arguments("/a\0b")]
    [Arguments("/C:/x")]
    [Arguments("/a:stream")]
    [Arguments("//server/share")]
    [Arguments("/a//b")]
    [Arguments("/a/")]
    [Arguments("a/b")]
    [Arguments("")]
    [Arguments("/con")]
    [Arguments("/CON.txt")]
    [Arguments("/x/Aux")]
    [Arguments("/lpt1")]
    [Arguments("/nul.")]
    [Arguments("/a.")]
    [Arguments("/a ")]
    [Arguments("/a/b?x")]
    [Arguments("/a*b")]
    public async Task FilePath_UnsafeAddress_IsRejected(string address) =>
        _ = await Assert.That(OutputPaths.FilePath(Root, address)).IsNull();

    [Test]
    public async Task FilePath_TooLongPath_IsRejected()
    {
        var address = "/" + string.Join('/', Enumerable.Repeat(new string('a', 50), 6));

        _ = await Assert.That(OutputPaths.FilePath(Root, address)).IsNull();
        _ = await Assert.That(OutputPaths.FilePath(Root, "/" + new string('a', 3000))).IsNull();
    }

    [Test]
    public async Task FilePath_ValidAddress_LiesInsideTheRoot()
    {
        _ = await Assert.That(OutputPaths.FilePath(Root, "/")).IsEqualTo(Path.Combine(Root, "index.html"));
        _ = await Assert
            .That(OutputPaths.FilePath(Root, "/posts/page/2"))
            .IsEqualTo(Path.Combine(Root, "posts", "page", "2", "index.html"));
        _ = await Assert.That(OutputPaths.FilePath(Root, "/connect")).IsNotNull();
    }
}
