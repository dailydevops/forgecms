namespace NetEvolve.ForgeCMS.Tests.Unit.Export;

using NetEvolve.ForgeCMS.Export;

public class OutputPathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "forgecms-out");

    [Test]
    [Arguments("/", new string[0])]
    [Arguments("/a", new[] { "a" })]
    [Arguments("/a/b.txt", new[] { "a", "b.txt" })]
    [Arguments("/console/nullable/com10", new[] { "console", "nullable", "com10" })]
    public async Task Segments_OfAnAllowedAddress(string address, string[] expected) =>
        _ = await Assert.That(OutputPaths.Segments(address)!).IsEquivalentTo(expected);

    [Test]
    [Arguments("")]
    [Arguments("a")]
    [Arguments("/a/")]
    [Arguments("/a//b")]
    [Arguments("/.")]
    [Arguments("/..")]
    [Arguments("/a/../b")]
    [Arguments("/a.")]
    [Arguments("/a ")]
    [Arguments("/c:")]
    [Arguments("/a*")]
    [Arguments("/a?")]
    [Arguments("/a\"")]
    [Arguments("/a<")]
    [Arguments("/a>")]
    [Arguments("/a|")]
    [Arguments("/a\\b")]
    [Arguments("/a\u0001")]
    [Arguments("/con")]
    [Arguments("/NUL.txt")]
    [Arguments("/a/lpt1")]
    [Arguments("/com0 .x")]
    public async Task Segments_OfADangerousAddress_IsNull(string address)
    {
        _ = await Assert.That(OutputPaths.Segments(address)).IsNull();
        _ = await Assert.That(OutputPaths.FilePath(Root, address)).IsNull();
    }

    [Test]
    public async Task FilePath_AddsIndexForPagesAndNamesAssets()
    {
        _ = await Assert.That(OutputPaths.FilePath(Root, "/")).IsEqualTo(Path.Combine(Root, "index.html"));
        _ = await Assert.That(OutputPaths.FilePath(Root, "/a/b")).IsEqualTo(Path.Combine(Root, "a", "b", "index.html"));
        _ = await Assert
            .That(OutputPaths.FilePath(Root, "/a/b.png", asset: true))
            .IsEqualTo(Path.Combine(Root, "a", "b.png"));
        _ = await Assert.That(OutputPaths.FilePath(Root, "/", asset: true)).IsNull();
    }

    [Test]
    public async Task FilePath_LongerThanTheLimit_IsNull()
    {
        var atLimit = new string('a', OutputPaths.MaxPathLength - Root.Length - 1);

        _ = await Assert.That(OutputPaths.FilePath(Root, "/" + atLimit, asset: true)).IsNotNull();
        _ = await Assert.That(OutputPaths.FilePath(Root, "/" + atLimit + "a", asset: true)).IsNull();
    }

    [Test]
    [Arguments("a.png", true)]
    [Arguments("a.pdf", true)]
    [Arguments("robots.txt", true)]
    [Arguments("", false)]
    [Arguments(".htaccess", false)]
    [Arguments("_headers", false)]
    [Arguments("_Redirects", false)]
    [Arguments("WEB.CONFIG", false)]
    [Arguments("a.html", false)]
    [Arguments("a.SVG", false)]
    [Arguments("a.js", false)]
    [Arguments("a.xml", false)]
    public async Task IsPlainDataName_RefusesActiveAndConfigurationFiles(string name, bool expected) =>
        _ = await Assert.That(OutputPaths.IsPlainDataName(name)).IsEqualTo(expected);

    [Test]
    public async Task IsSameOrBelow_ComparesWholeSegments()
    {
        var parent = Path.Combine(Root, "p");

        _ = await Assert.That(OutputPaths.IsSameOrBelow(parent, parent)).IsTrue();
        _ = await Assert.That(OutputPaths.IsSameOrBelow(Path.Combine(parent, "c"), parent)).IsTrue();
        _ = await Assert.That(OutputPaths.IsSameOrBelow(parent + "x", parent)).IsFalse();
        _ = await Assert.That(OutputPaths.IsSameOrBelow(Root, parent)).IsFalse();
        _ = await Assert
            .That(OutputPaths.IsSameOrBelow(Path.Combine(parent, "c"), parent + Path.DirectorySeparatorChar))
            .IsTrue();
    }

    [Test]
    public async Task RealPath_ReplacesLinksOnTheWay()
    {
        var work = Directory.CreateTempSubdirectory("forgecms-real-").FullName;
        try
        {
            var real = OutputPaths.RealPath(work);
            var target = Directory.CreateDirectory(Path.Combine(real, "target")).FullName;
            var link = Path.Combine(real, "link");
            _ = Directory.CreateSymbolicLink(link, target);

            _ = await Assert
                .That(OutputPaths.RealPath(Path.Combine(link, "sub") + "/"))
                .IsEqualTo(Path.Combine(target, "sub"));
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }
}
