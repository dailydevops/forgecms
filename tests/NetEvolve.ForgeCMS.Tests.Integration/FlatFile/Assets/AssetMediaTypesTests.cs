namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using NetEvolve.ForgeCMS.FlatFile.Assets;

public class AssetMediaTypesTests
{
    [Test]
    [Arguments("image/png", "image/png")]
    [Arguments("IMAGE/PNG", "image/png")]
    [Arguments(" image/png ; charset=utf-8", "image/png")]
    [Arguments("Text/Plain; charset=UTF-8", "text/plain")]
    public async Task TryGetAllowed_ListedType_ReturnsLowercaseWithoutParameters(string input, string expected)
    {
        _ = await Assert.That(AssetMediaTypes.TryGetAllowed(input, out var canonical)).IsTrue();
        _ = await Assert.That(canonical).IsEqualTo(expected);
    }

    [Test]
    [Arguments("text/html")]
    [Arguments("TEXT/HTML; charset=utf-8")]
    [Arguments("application/xhtml+xml")]
    [Arguments("text/javascript")]
    [Arguments("application/javascript")]
    [Arguments("text/css")]
    [Arguments("image/svg+xml")]
    [Arguments("application/octet-stream")]
    [Arguments("image/*")]
    [Arguments("image")]
    public async Task TryGetAllowed_UnlistedType_ReturnsFalse(string input) =>
        _ = await Assert.That(AssetMediaTypes.TryGetAllowed(input, out _)).IsFalse();

    [Test]
    [Arguments("media/a.PNG", "image/png")]
    [Arguments("media/a.jpeg", "image/jpeg")]
    [Arguments("media/a.html", "application/octet-stream")]
    [Arguments("media/a.svg", "application/octet-stream")]
    [Arguments("media/a.js", "application/octet-stream")]
    [Arguments("media/noextension", "application/octet-stream")]
    public async Task FromExtension_MapsOnlyListedTypes(string path, string expected) =>
        _ = await Assert.That(AssetMediaTypes.FromExtension(path)).IsEqualTo(expected);

    [Test]
    public async Task AllowList_NeverContainsExecutableOrScriptableTypes()
    {
        var all = AssetMediaTypes.All;

        _ = await Assert.That(all).DoesNotContain("text/html");
        _ = await Assert.That(all).DoesNotContain("image/svg+xml");
        _ = await Assert.That(all).DoesNotContain("application/octet-stream");
        _ = await Assert.That(all.Any(t => t.Contains("javascript", StringComparison.Ordinal))).IsFalse();
    }
}
