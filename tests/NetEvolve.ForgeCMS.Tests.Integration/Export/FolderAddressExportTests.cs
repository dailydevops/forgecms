namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export of folder pages: output paths stay, links and files follow the canonical address (WP-120d).</summary>
public partial class FolderAddressExportTests
{
    [GeneratedRegex("<img src=\"([^\"]*)\"")]
    private static partial Regex ImageSource();

    [Test]
    public async Task Export_FolderPageAndOverviews_KeepTheirOutputFilesAndCarryTheCanonicalAddress(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(
            new AssetPath("pages/docs/guide/pic.png"),
            new MemoryStream([1, 2, 3]),
            "image/png",
            null,
            ct
        );
        List<SeedPage> pages =
        [
            .. StandardSite.Pages(),
            new("pages/docs/guide/index.md", "Guide", "![pic](pic.png)"),
            new("pages/docs/guide/pic.png", "pic"),
            new("posts/hello/index.md", "Hello", "x", null, StandardSite.Day.AddDays(50)),
        ];
        await using var host = await ExportHost.StartStandardAsync(
            pages: pages,
            configureServices: (s, _) => s.AddSingleton<IAssetStore>(assets),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        Console.WriteLine(
            "EXPORTED: "
                + string.Join(", ", result.Exported)
                + " | SKIPPED: "
                + string.Join(", ", result.Skipped)
                + " | W: "
                + string.Join(";", host.Warnings)
        );
        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(result.Exported)
            .Contains("/docs/guide/")
            .And.Contains("/posts/")
            .And.Contains("/posts/hello/")
            .And.Contains("/docs/guide/pic.png")
            .And.Contains("/about")
            .And.Contains("/");
        var guide = Path.Combine(host.Output, "docs", "guide");
        _ = await Assert.That(File.Exists(Path.Combine(guide, "index.html"))).IsTrue();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "posts", "hello", "index.html"))).IsTrue();
        _ = await Assert.That(File.Exists(Path.Combine(guide, "pic.png"))).IsTrue();
        _ = await Assert
            .That(Directory.EnumerateFiles(host.Output, "*", SearchOption.AllDirectories).Count())
            .IsEqualTo(
                Directory
                    .EnumerateFiles(host.Output, "*", SearchOption.AllDirectories)
                    .Select(f => Path.GetRelativePath(host.Output, f))
                    .Distinct(StringComparer.Ordinal)
                    .Count()
            );

        // The reference of the exported page is where a browser looks for it, beside the page.
        var html = await File.ReadAllTextAsync(Path.Combine(guide, "index.html"), ct);
        var src = ImageSource().Match(html).Groups[1].Value;
        _ = await Assert.That(src).IsEqualTo("pic.png");
        _ = await Assert.That(File.Exists(Path.Combine(guide, src))).IsTrue();

        var overview = await File.ReadAllTextAsync(Path.Combine(host.Output, "posts", "index.html"), ct);
        _ = await Assert.That(overview).Contains("<a href=\"/posts/hello/\">Hello</a>");
        _ = await Assert.That(overview).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(overview).DoesNotContain("href=\"/posts\"");
        var second = await File.ReadAllTextAsync(Path.Combine(host.Output, "posts", "page", "2", "index.html"), ct);
        _ = await Assert.That(second).Contains("rel=\"prev\" href=\"/posts/\"");
    }

    [Test]
    public async Task Export_PageLocalFileOfAMovedFolderPage_IsWrittenBelowThePermalink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(new AssetPath("pages/team/photo.png"), new MemoryStream([1]), "image/png", null, ct);
        await using var host = await ExportHost.StartStandardAsync(
            pages:
            [
                .. StandardSite.Pages(),
                new("pages/team/index.md", "Team", "x", StandardSite.Meta(("permalink", "/crew"))),
                new("pages/team/photo.png", "photo"),
            ],
            configureServices: (s, _) => s.AddSingleton<IAssetStore>(assets),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/crew/").And.Contains("/crew/photo.png");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "crew", "index.html"))).IsTrue();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "crew", "photo.png"))).IsTrue();
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "team"))).IsFalse();
    }
}
