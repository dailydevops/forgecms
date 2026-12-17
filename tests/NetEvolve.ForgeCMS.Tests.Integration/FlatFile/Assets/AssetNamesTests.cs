namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using NetEvolve.ForgeCMS.FlatFile.Assets;

public class AssetNamesTests
{
    [Test]
    [Arguments("media/a.md")]
    [Arguments("media/a.MD")]
    [Arguments("media/a.Markdown")]
    [Arguments("media/a.yaml")]
    [Arguments("media/a.YML")]
    [Arguments("media/forgecms.YAML")]
    [Arguments("media/a.png.meta.json")]
    [Arguments("media/a.png.META.JSON")]
    [Arguments("media/.hidden.png")]
    [Arguments("media/.git/a.png")]
    public async Task IsForbidden_ForbiddenNames_ReturnsTrue(string path) =>
        _ = await Assert.That(AssetNames.IsForbidden(path)).IsTrue();

    [Test]
    [Arguments("media/a.png")]
    [Arguments("media/a.json")]
    [Arguments("media/md/a.png")]
    [Arguments("media/a.mdx.png")]
    public async Task IsForbidden_OrdinaryNames_ReturnsFalse(string path) =>
        _ = await Assert.That(AssetNames.IsForbidden(path)).IsFalse();
}
