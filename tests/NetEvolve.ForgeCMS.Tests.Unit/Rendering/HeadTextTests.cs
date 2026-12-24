namespace NetEvolve.ForgeCMS.Tests.Unit.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Rendering;

public class HeadTextTests
{
    private static readonly SiteConfiguration Site = new(
        "Synthetic Site",
        new Uri("https://example.test/base/"),
        [new CollectionDefinition("pages", "pages", new UrlPattern("/{path}"), null, "PageLayout")],
        null,
        "en"
    );

    [Test]
    [Arguments(null, null)]
    [Arguments("", null)]
    [Arguments(" \t\r\n ", null)]
    [Arguments("\u0000\u0007", null)]
    [Arguments("  a   b  ", "a b")]
    [Arguments("a\u0000b", "ab")]
    [Arguments("a\r\n\t b", "a b")]
    [Arguments("a\u202Eb", "ab")]
    [Arguments("a\uD800b", "ab")]
    [Arguments("<b>a</b> & \"c\"", "<b>a</b> & \"c\"")]
    public async Task Clean_TrimsCollapsesAndRemovesControlCharacters(string? text, string? expected) =>
        _ = await Assert.That(HeadText.Clean(text, 100)).IsEqualTo(expected);

    [Test]
    public async Task Clean_CutsOnATextElementBoundary_AndTrimsTheCut()
    {
        _ = await Assert.That(HeadText.Clean("abc def", 4)).IsEqualTo("abc");
        _ = await Assert.That(HeadText.Clean("ab\U0001F44D", 3)).IsEqualTo("ab");
        _ = await Assert.That(HeadText.Clean("ab\U0001F44D", 4)).IsEqualTo("ab\U0001F44D");
        _ = await Assert.That(HeadText.Clean("ae\u0301", 2)).IsEqualTo("a");
    }

    [Test]
    [Arguments("/a/b.png", "https://example.test/base/a/b.png")]
    [Arguments("https://cdn.example.org/a.png", "https://cdn.example.org/a.png")]
    [Arguments("/", null)]
    [Arguments("//host/a.png", null)]
    [Arguments("javascript:alert(1)", null)]
    [Arguments("/a\\b.png", null)]
    [Arguments("/a%2e%2e/b.png", null)]
    [Arguments("/a/./b.png", null)]
    [Arguments("https://u@host/a.png", null)]
    public async Task Image_AcceptsOnlySiteRelativeAndHttpAddresses(string text, string? expected) =>
        _ = await Assert.That(HeadText.Image(Site, text)?.AbsoluteUri).IsEqualTo(expected);

    [Test]
    public async Task Image_NotAText_IsNull()
    {
        _ = await Assert.That(HeadText.Image(Site, 5)).IsNull();
        _ = await Assert.That(HeadText.Image(Site, null)).IsNull();
    }
}
