namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export of section overviews below a collection root and their paging pages (WP-125e).</summary>
public partial class SectionOverviewExportTests
{
    [GeneratedRegex("href=\"(/[^\"]*)\"")]
    private static partial Regex InternalLink();

    private static IReadOnlyList<CollectionDefinition> Docs(
        PagingStyle style = PagingStyle.Path,
        string pattern = "/docs/{path}"
    ) => [new("docs", "docs", new UrlPattern(pattern), null, "PageLayout", ListingPlaces.None, 2, style, "page")];

    private static SeedPage Page(string path, params (string Key, object? Value)[] meta) =>
        new(path, Path.GetFileNameWithoutExtension(path), "body", StandardSite.Meta(meta));

    private static IReadOnlyList<SeedPage> Site() =>
        [
            new("docs/index.md", "Docs home", "See [the guide](/docs/guide/) and [more](/docs/auto/)."),
            new("docs/guide/_index.md", "The Guide", "Guide intro"),
            Page("docs/guide/a.md"),
            Page("docs/guide/b.md"),
            Page("docs/guide/c.md"),
            Page("docs/guide/deep/x/y.md"),
            Page("docs/auto/one.md"),
            Page("docs/sub/index.md"),
            Page("docs/sub/z.md"),
            new("docs/drafty/_index.md", "Drafty", "x"),
            Page("docs/drafty/d.md", ("draft", true)),
        ];

    private static string Out(ExportHost host, params string[] segments) => Path.Combine([host.Output, .. segments]);

    [Test]
    public async Task Export_SectionOverviews_AreWrittenWithTheirPagingAndNestedFolders(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(result.Exported)
            .Contains("/docs/guide/")
            .And.Contains("/docs/guide/page/2")
            .And.Contains("/docs/guide/deep/")
            .And.Contains("/docs/guide/deep/x/")
            .And.Contains("/docs/auto/");
        foreach (var file in new[] { "guide", "guide/page/2", "guide/deep", "guide/deep/x", "auto" })
        {
            _ = await Assert.That(File.Exists(Out(host, "docs", file, "index.html"))).IsTrue();
        }

        var guide = await File.ReadAllTextAsync(Out(host, "docs", "guide", "index.html"), ct);
        _ = await Assert.That(guide).Contains("The Guide");
        // A section file serves the guide overview of its folder: sorted entries a, b on page 1, c plus the nested page after.
        _ = await Assert.That(guide).Contains("rel=\"next\" href=\"/docs/guide/page/2\"");
    }

    [Test]
    public async Task Export_SectionOverview_HasTheBytesOfTheRunningSite(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), serve: true, cancellationToken: ct);
        using var client = host.App.GetTestServer().CreateClient();

        _ = await host.ExportAsync(cancellationToken: ct);

        foreach (
            var (address, file) in new[]
            {
                ("/docs/guide/", "guide"),
                ("/docs/guide/page/2", "guide/page/2"),
                ("/docs/auto/", "auto"),
            }
        )
        {
            var served = await client.GetStringAsync(new Uri(address, UriKind.Relative), ct);
            var written = await File.ReadAllTextAsync(Out(host, "docs", file, "index.html"), ct);
            _ = await Assert.That(written).IsEqualTo(served);
        }
    }

    [Test]
    public async Task Export_FolderServedByAPage_IsWrittenOnceAsThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported.Count(a => a == "/docs/sub/")).IsEqualTo(1);
        _ = await Assert.That(result.Exported.Count(a => a == "/docs/")).IsEqualTo(1);
        var sub = await File.ReadAllTextAsync(Out(host, "docs", "sub", "index.html"), ct);
        _ = await Assert.That(sub).Contains("<article class=\"page\">");
        _ = await Assert.That(sub).DoesNotContain("class=\"list\"");
        _ = await Assert.That(result.Skipped).DoesNotContain("/docs/sub/");
    }

    [Test]
    public async Task Export_DraftSection_IsNotWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), serve: true, cancellationToken: ct);
        using var client = host.App.GetTestServer().CreateClient();

        var result = await host.ExportAsync(cancellationToken: ct);

        var served = await client.GetAsync(new Uri("/docs/drafty/", UriKind.Relative), ct);
        _ = await Assert.That((int)served.StatusCode).IsEqualTo(404);
        _ = await Assert.That(Directory.Exists(Out(host, "docs", "drafty"))).IsFalse();
        _ = await Assert.That(result.Exported).DoesNotContain("/docs/drafty/");
        _ = await Assert.That(result.Skipped).DoesNotContain("/docs/drafty/");
        // A draft entry never shows in the list of its section.
        var guide = await File.ReadAllTextAsync(Out(host, "docs", "guide", "index.html"), ct);
        _ = await Assert.That(guide).DoesNotContain("drafty");
    }

    [Test]
    public async Task Export_AllInternalLinks_PointToExportedFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var links = 0;
        foreach (var file in Directory.EnumerateFiles(host.Output, "*.html", SearchOption.AllDirectories))
        {
            var html = await File.ReadAllTextAsync(file, ct);
            foreach (Match match in InternalLink().Matches(html))
            {
                links++;
                var target = match.Groups[1].Value.TrimStart('/').TrimEnd('/');
                var exists =
                    File.Exists(Path.Combine(host.Output, target))
                    || File.Exists(Path.Combine(host.Output, target, "index.html"));
                _ = await Assert.That(exists).IsTrue().Because($"{match.Groups[1].Value} in {file}");
            }
        }

        _ = await Assert.That(links).IsGreaterThan(3);
    }

    [Test]
    public async Task Export_AddressThatCollides_AnswersNotFoundAndIsNotWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages = [.. Site(), Page("docs/other.md", ("permalink", "/docs/auto"))];
        await using var host = await ExportHost.StartAsync(Docs(), pages, serve: true, cancellationToken: ct);
        using var client = host.App.GetTestServer().CreateClient();

        var result = await host.ExportAsync(cancellationToken: ct);

        var served = await client.GetAsync(new Uri("/docs/auto/", UriKind.Relative), ct);
        _ = await Assert.That((int)served.StatusCode).IsEqualTo(404);
        _ = await Assert.That(result.Exported).DoesNotContain("/docs/auto/");
        _ = await Assert.That(File.Exists(Out(host, "docs", "auto", "index.html"))).IsFalse();
    }

    [Test]
    public async Task Export_SectionOfOnlyDrafts_FollowsTheRunningSite(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages = [.. Site(), Page("docs/hidden/h.md", ("draft", true))];
        await using var host = await ExportHost.StartAsync(Docs(), pages, serve: true, cancellationToken: ct);
        using var client = host.App.GetTestServer().CreateClient();

        var result = await host.ExportAsync(cancellationToken: ct);

        var served = await client.GetAsync(new Uri("/docs/hidden/", UriKind.Relative), ct);
        _ = await Assert.That((int)served.StatusCode).IsEqualTo(404);
        _ = await Assert.That(Directory.Exists(Out(host, "docs", "hidden"))).IsFalse();
        _ = await Assert.That(result.Exported.Concat(result.Skipped)).DoesNotContain("/docs/hidden/");
    }

    [Test]
    public async Task Export_QueryStylePagingInASection_SkipsFollowUpPagesAndNamesTheSection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(PagingStyle.Query), Site(), cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/docs/guide/");
        _ = await Assert.That(result.Skipped).Contains("/docs/guide/");
        _ = await Assert.That(Directory.Exists(Out(host, "docs", "guide", "page"))).IsFalse();
    }

    [Test]
    public async Task Export_FailingSectionQuery_IsFailedAndTheOtherSectionsContinue(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(
            Docs(),
            Site(),
            configureServices: (s, p) =>
                s.AddSingleton<IContentRouteIndex>(
                    new WrappedIndex(p.Index)
                    {
                        BeforeListed = folder =>
                        {
                            if (folder is { Value: "docs/guide" })
                            {
                                throw new IOException("section query failed");
                            }
                        },
                    }
                ),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/docs/guide/");
        _ = await Assert.That(File.Exists(Out(host, "docs", "guide", "index.html"))).IsFalse();
        _ = await Assert.That(result.Exported).Contains("/docs/auto/").And.Contains("/docs/guide/deep/");
    }

    [Test]
    public async Task Export_SymbolicLinkAsSectionFolder_IsNeverFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);
        var outside = Path.Combine(host.Work, "outside");
        _ = Directory.CreateDirectory(outside);
        _ = Directory.CreateDirectory(Out(host, "docs"));
        _ = Directory.CreateSymbolicLink(Out(host, "docs", "guide"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(Directory.GetFileSystemEntries(outside)).IsEmpty();
        _ = await Assert.That(result.Failed).Contains("/docs/guide/");
        _ = await Assert.That(result.Exported).Contains("/docs/auto/");
    }

    [Test]
    public async Task Export_WithOverwrite_ReplacesASectionFileAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);
        var stale = Out(host, "docs", "auto", "index.html");
        var foreign = Out(host, "docs", "auto", "keep.txt");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        await File.WriteAllTextAsync(stale, "old", ct);
        await File.WriteAllTextAsync(foreign, "keep", ct);

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();
        _ = await Assert.That(await File.ReadAllTextAsync(stale, ct)).IsEqualTo("old");

        _ = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(await File.ReadAllTextAsync(stale, ct)).Contains("<section class=\"list\">");
        _ = await Assert.That(await File.ReadAllTextAsync(foreign, ct)).IsEqualTo("keep");
    }

    [Test]
    public async Task Export_ToAContentRootMarker_IsRefusedBeforeAnySectionIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);
        _ = Directory.CreateDirectory(host.Output);
        await File.WriteAllTextAsync(Out(host, "forgecms.yaml"), "title: x", ct);

        _ = await Assert
            .That(() => host.ExportAsync(overwrite: true, cancellationToken: ct))
            .Throws<ArgumentException>();

        _ = await Assert.That(Directory.Exists(Out(host, "docs"))).IsFalse();
    }

    [Test]
    public async Task Export_ToAProtectedDirectory_IsRefusedBeforeAnySectionIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartAsync(Docs(), Site(), cancellationToken: ct);
        var protectedDirectory = Path.Combine(AppContext.BaseDirectory, "sub-" + Guid.NewGuid().ToString("N"));

        _ = await Assert
            .That(() => host.ExportAsync(overwrite: true, directory: protectedDirectory, cancellationToken: ct))
            .Throws<ArgumentException>();

        _ = await Assert.That(Directory.Exists(Path.Combine(protectedDirectory, "docs"))).IsFalse();
    }

    [Test]
    public async Task Export_FoldersDifferingOnlyInCase_WithCaseInsensitiveFiles_WriteOnceAndReport(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages = [Page("docs/Team/a.md"), Page("docs/team/b.md")];
        await using var host = await ExportHost.StartAsync(
            Docs(),
            pages,
            configureServices: (s, _) =>
                s.AddScoped(sp =>
                {
                    var exporter = ActivatorUtilities.CreateInstance<StaticExporter>(sp);
                    exporter.FileComparer = StringComparer.OrdinalIgnoreCase;
                    return exporter;
                }),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        var both = result
            .Exported.Concat(result.Skipped)
            .Where(a =>
                a.StartsWith("/docs/", StringComparison.OrdinalIgnoreCase)
                && a.EndsWith("/team/", StringComparison.OrdinalIgnoreCase)
            )
            .ToList();
        _ = await Assert.That(both.Count).IsEqualTo(2);
        _ = await Assert
            .That(result.Skipped.Count(a => a.EndsWith("/team/", StringComparison.OrdinalIgnoreCase)))
            .IsEqualTo(1);
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("already written", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_HostileFolderNames_NeverWriteOutsideTheTarget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages =
        [
            Page("docs/%2e%2e/a.md"),
            Page("docs/%2F/b.md"),
            Page("docs/ctl\u0001/c.md"),
            Page("docs/a\tb/d.md"),
            Page("docs/CON/e.md"),
            Page("docs/ ../f.md"),
        ];
        await using var host = await ExportHost.StartAsync(Docs(), pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(Directory.GetFileSystemEntries(host.Work).Select(f => Path.GetFileName(f)!).Order())
            .IsEquivalentTo(["out", "wwwroot"]);
        foreach (var file in Directory.EnumerateFiles(host.Output, "*", SearchOption.AllDirectories))
        {
            _ = await Assert
                .That(
                    Path.GetFullPath(file)
                        .StartsWith(host.Output + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                )
                .IsTrue();
        }

        // The encoded sequence is a literal folder name inside the target, never a parent reference.
        _ = await Assert.That(result.Exported).Contains("/docs/%2e%2e/");
        _ = await Assert.That(File.Exists(Out(host, "docs", "%2e%2e", "index.html"))).IsTrue();
        var names = result.Exported.Concat(result.Skipped).Concat(result.Failed).ToList();
        _ = await Assert.That(names.All(n => n.All(ch => !char.IsControl(ch)))).IsTrue();
    }
}
