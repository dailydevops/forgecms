namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;

public class AssetReferenceTests
{
    internal static AssetInfo Info(string path, string type = "image/png") =>
        new()
        {
            Id = AssetId.New(),
            Path = new AssetPath(path),
            ContentType = type,
            Length = 1,
            Version = new AssetVersion("v1"),
            LastModified = DateTimeOffset.UnixEpoch,
        };

    [Test]
    [Arguments("media/my pic.png", "/media/my%20pic.png")]
    [Arguments("media/mädchen.png", "/media/m%C3%A4dchen.png")]
    [Arguments("media/a(b)#c?d%e.png", "/media/a%28b%29%23c%3Fd%25e.png")]
    [Arguments("media/sub dir/x.png", "/media/sub%20dir/x.png")]
    public async Task Image_AddressIsSiteAbsolute_WithEncodedSegments(string path, string address)
    {
        var markdown = AssetReference.Build(Info(path), "Logo");

        _ = await Assert.That(markdown).IsEqualTo($"![Logo]({address})");
    }

    [Test]
    public async Task Pdf_IsALink_WithTheFileNameAsDefaultText()
    {
        var markdown = AssetReference.Build(Info("media/doc.pdf", "application/pdf"), "");

        _ = await Assert.That(markdown).IsEqualTo("[doc.pdf](/media/doc.pdf)");
    }

    [Test]
    public async Task Pdf_UsesTheGivenText_WhenThereIsOne()
    {
        var markdown = AssetReference.Build(Info("media/doc.pdf", "application/pdf"), "Manual");

        _ = await Assert.That(markdown).IsEqualTo("[Manual](/media/doc.pdf)");
    }

    [Test]
    public async Task Pdf_FileNameAsText_IsEscaped()
    {
        var markdown = AssetReference.Build(Info("media/a_b[1].pdf", "application/pdf"), " ");

        _ = await Assert.That(markdown).IsEqualTo("[a\\_b\\[1\\].pdf](/media/a_b%5B1%5D.pdf)");
    }

    [Test]
    public async Task Alt_EscapesEveryMarkdownSpecialCharacter()
    {
        var markdown = AssetReference.Build(Info("media/a.png"), "\\[]<>*_`!#|&");

        _ = await Assert.That(markdown).IsEqualTo("![\\\\\\[\\]\\<\\>\\*\\_\\`\\!\\#\\|\\&](/media/a.png)");
    }

    [Test]
    public async Task Alt_LineBreaksAndControlCharacters_BecomeSpaces()
    {
        var markdown = AssetReference.Build(Info("media/a.png"), "one\r\ntwo\tthree\u0007four");

        _ = await Assert.That(markdown).IsEqualTo("![one  two three four](/media/a.png)");
    }

    [Test]
    public async Task Alt_HostileText_CannotCloseTheLabelOrStartAnother()
    {
        var markdown = AssetReference.Build(Info("media/a.png"), "](https://evil.example)<script>");

        _ = await Assert.That(markdown).IsEqualTo("![\\](https://evil.example)\\<script\\>](/media/a.png)");
    }

    [Test]
    public async Task HostileFileName_StaysInsideTheAddress()
    {
        var markdown = AssetReference.Build(Info("media/x](http.png)"), "A");

        _ = await Assert.That(markdown).IsEqualTo("![A](/media/x%5D%28http.png%29)");
    }
}
