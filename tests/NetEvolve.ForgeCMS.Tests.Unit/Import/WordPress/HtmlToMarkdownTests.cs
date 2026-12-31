namespace NetEvolve.ForgeCMS.Tests.Unit.Import.WordPress;

using NetEvolve.ForgeCMS.Import.WordPress;

public sealed class HtmlToMarkdownTests
{
    private static string Convert(string html) =>
        HtmlToMarkdown.Convert(html, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    [Test]
    [Arguments("http://example.invalid/a")]
    [Arguments("https://example.invalid/a")]
    [Arguments("mailto:a@example.invalid")]
    [Arguments("tel:+100000000")]
    [Arguments("about/team")]
    public async Task Link_WithAllowedTarget_IsKept(string href) =>
        _ = await Assert.That(Convert($"<p><a href=\"{href}\">text</a></p>")).IsEqualTo($"[text]({href})");

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments("JavaScript:alert(1)")]
    [Arguments("data:text/html,x")]
    [Arguments("ftp://example.invalid/a")]
    [Arguments("vbscript:x")]
    public async Task Link_WithOtherScheme_KeepsOnlyTheText(string href) =>
        _ = await Assert.That(Convert($"<p><a href=\"{href}\">text</a></p>")).IsEqualTo("text");

    [Test]
    public async Task Link_NamedByItsAddress_IsNotRepeated() =>
        _ = await Assert
            .That(Convert("<p><a href=\"https://example.invalid/a\">https://example.invalid/a</a></p>"))
            .IsEqualTo("https://example.invalid/a");

    [Test]
    public async Task CommentsAndUnknownTags_AreRemoved() =>
        _ = await Assert.That(Convert("<p>a<!-- hidden --><custom>gone</custom>b</p>")).IsEqualTo("ab");
}
