namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using System.Security.Cryptography;

public class HighlightJsTests
{
    private static string Dir => Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "lib", "highlightjs");

    [Test]
    public async Task ShippedFile_HasPinnedHashAndSize(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Dir, "highlight.min.js"), cancellationToken);

        _ = await Assert.That(bytes.Length).IsEqualTo(137_589);
        _ = await Assert
            .That(Convert.ToHexStringLower(SHA256.HashData(bytes)))
            .IsEqualTo("06304a5de1d3fa5b5d4029e6036b083d061e9f023f27e1ee9cc03a504fa92aba");
    }

    [Test]
    public async Task License_ShipsBesideFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var text = await File.ReadAllTextAsync(Path.Combine(Dir, "LICENSE"), cancellationToken);

        _ = await Assert.That(text).Contains("BSD 3-Clause License");
    }

    [Test]
    public async Task CodeLoader_InjectsHighlightOnlyWhenPreCodeExists(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(
            Path.Combine(ThemeRender.ProjectDirectory, "wwwroot", "code.js"),
            cancellationToken
        );

        _ = await Assert
            .That(js)
            .Contains("querySelector(\"pre code\")")
            .And.Contains("/_content/NetEvolve.ForgeCMS.Theme.Default/lib/highlightjs/highlight.min.js");
    }

    [Test]
    public async Task SiteLayout_LoadsCodeLoaderAtEndOfBody()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(NetEvolve.ForgeCMS.Abstractions.Templates.SiteLayout),
            ThemeRender.Layout()
        );

        _ = await Assert
            .That(html)
            .Contains("<script src=\"/_content/NetEvolve.ForgeCMS.Theme.Default/code.js\" defer></script></body>");
        _ = await Assert.That(html).DoesNotContain("highlight.min.js");
    }
}
