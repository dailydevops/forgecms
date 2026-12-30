namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Mermaid;

using System.Security.Cryptography;

public class MermaidAssetTests
{
    private static string Root => Path.Combine(FindProject(), "wwwroot");

    private static string FindProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Mermaid plugin project not found.");
    }

    [Test]
    public async Task ShippedFile_HasPinnedHashAndSize(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bytes = await File.ReadAllBytesAsync(
            Path.Combine(Root, "lib", "mermaid", "mermaid.min.js"),
            cancellationToken
        );

        _ = await Assert.That(bytes.Length).IsEqualTo(2_661_855);
        _ = await Assert
            .That(Convert.ToHexStringLower(SHA256.HashData(bytes)))
            .IsEqualTo("bf855332d909c8a5ec994c173e012110dea009ff1fc5d562cd736a76d4971bc5");
    }

    [Test]
    public async Task License_AndNotices_ShipBesideTheFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dir = Path.Combine(Root, "lib", "mermaid");

        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(dir, "LICENSE"), cancellationToken))
            .Contains("MIT License");
        _ = await Assert.That(File.Exists(Path.Combine(dir, "THIRD_PARTY_NOTICES"))).IsTrue();
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(dir, "ORIGIN.md"), cancellationToken))
            .Contains("13.0.0");
    }

    [Test]
    public async Task Loader_ReturnsBeforeAnyRequest_WhenThePageHasNoMermaidBlock(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(Path.Combine(Root, "mermaid-loader.js"), cancellationToken);

        var guard = js.IndexOf("querySelectorAll(\"pre.mermaid\")", StringComparison.Ordinal);
        var ret = js.IndexOf("return;", guard, StringComparison.Ordinal);
        var request = js.IndexOf("createElement(\"script\")", StringComparison.Ordinal);

        _ = await Assert.That(guard).IsGreaterThanOrEqualTo(0);
        _ = await Assert.That(js.Substring(guard, ret - guard)).Contains("length === 0");
        _ = await Assert.That(ret).IsLessThan(request);
    }

    [Test]
    public async Task Loader_UsesOnlyLocalScript_StrictMode_AndTheCssom(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(Path.Combine(Root, "mermaid-loader.js"), cancellationToken);

        _ = await Assert
            .That(js)
            .Contains(
                "script.src = \"/_content/NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid/lib/mermaid/mermaid.min.js\""
            )
            .And.Contains("securityLevel: \"strict\"")
            .And.Contains("adoptedStyleSheets")
            .And.Contains("data-theme")
            .And.Contains("prefers-color-scheme");
        _ = await Assert.That(js).DoesNotContain("http://").And.DoesNotContain("https://");
    }

    [Test]
    public async Task Loader_KeepsTheSourceVisible_ForAnInvalidDiagram(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(Path.Combine(Root, "mermaid-loader.js"), cancellationToken);

        _ = await Assert.That(js).Contains("item.pre.hidden = false").And.Contains("suppressErrorRendering: true");
    }
}
