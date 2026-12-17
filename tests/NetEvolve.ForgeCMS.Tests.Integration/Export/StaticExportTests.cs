namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class StaticExportTests
{
    private static string Tree(string root) =>
        string.Join(
            "\n\n",
            Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .Select(f => $"=== {f}\n{File.ReadAllText(Path.Combine(root, f), Encoding.UTF8)}")
        );

    [Test]
    public async Task Export_FixtureSite_MatchesTheSnapshot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Verify(Tree(host.Output) + "\n\nExported: " + string.Join(", ", result.Exported.Order()), "txt");
    }

    [Test]
    public async Task Export_Drafts_AreNeverWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new(
                "pages/wip.md",
                "Work in progress",
                "x",
                StandardSite.Meta(("draft", true), ("permalink", "/hidden/place"))
            ),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        var all = Tree(host.Output);
        _ = await Assert.That(all).DoesNotContain("Secret").And.DoesNotContain("Work in progress");
        _ = await Assert.That(all).DoesNotContain("hidden");
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "secret"))).IsFalse();
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "hidden"))).IsFalse();
        _ = await Assert
            .That(
                result
                    .Exported.Concat(result.Skipped)
                    .Concat(result.Failed)
                    .Any(e => e.Contains("hidden", StringComparison.Ordinal))
            )
            .IsFalse();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "404.html"))).IsFalse();
    }

    [Test]
    public async Task Export_NonEmptyDirectory_IsRefusedWithoutOverwrite(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        _ = Directory.CreateDirectory(host.Output);
        var foreign = Path.Combine(host.Output, "foreign.txt");
        await File.WriteAllTextAsync(foreign, "keep", ct);

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();

        _ = await Assert.That(Directory.GetFileSystemEntries(host.Output)).HasSingleItem();
    }

    [Test]
    public async Task Export_WithOverwrite_ReplacesItsFilesAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var foreign = Path.Combine(host.Output, "foreign.txt");
        var stale = Path.Combine(host.Output, "about", "index.html");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        await File.WriteAllTextAsync(foreign, "keep", ct);
        await File.WriteAllTextAsync(stale, "old", ct);

        _ = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(await File.ReadAllTextAsync(foreign, ct)).IsEqualTo("keep");
        _ = await Assert.That(await File.ReadAllTextAsync(stale, ct)).Contains("About us");
    }

    [Test]
    public async Task Export_QueryStylePaging_WarnsOncePerCollectionAndSkipsFollowUpPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(PagingStyle.Query, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "posts", "index.html"))).IsTrue();
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "posts", "page"))).IsFalse();
        _ = await Assert
            .That(host.Warnings.Count(w => w.Contains("query string", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert.That(result.Skipped).Contains("posts");
    }

    [Test]
    public async Task Export_RejectedAddress_IsSkippedWithWarningAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new("pages/con.md", "Device", "x"),
            new("pages/_content/x.md", "Reserved", "x"),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/con").And.Contains("/_content/x");
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("'/con'", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(result.Exported).Contains("/about");
        _ = await Assert.That(Directory.GetDirectories(host.Output).Select(Path.GetFileName)).DoesNotContain("con");
    }

    [Test]
    public async Task Export_SymbolicLinkInsideTheOutput_IsNeverFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var outside = Path.Combine(host.Work, "outside");
        _ = Directory.CreateDirectory(outside);
        _ = Directory.CreateDirectory(host.Output);
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Output, "about"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(Directory.GetFileSystemEntries(outside)).IsEmpty();
        _ = await Assert.That(result.Failed).Contains("/about");
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
    }

    [Test]
    public async Task Export_SymbolicLinkAsTarget_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var real = Path.Combine(host.Work, "real");
        _ = Directory.CreateDirectory(real);
        _ = Directory.CreateSymbolicLink(host.Output, real);

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<ArgumentException>();

        _ = await Assert.That(Directory.GetFileSystemEntries(real)).IsEmpty();
    }

    [Test]
    public async Task Export_BrokenWrite_FailsOnlyThatPageAndLeavesNoTemporaryFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        // A directory where the file must go makes the final move fail.
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "about", "index.html"));

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/about");
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_ProtectedDirectories_AreRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var contentRoot = "content-" + Guid.NewGuid().ToString("N");
        await using var host = await ExportHost.StartStandardAsync(
            configuration: new Dictionary<string, string?> { ["ForgeCms:ContentRoot"] = contentRoot },
            cancellationToken: ct
        );
        var hostRoot = host.App.Environment.ContentRootPath;
        var candidates = new[]
        {
            Path.Combine(hostRoot, contentRoot),
            Path.Combine(hostRoot, contentRoot, "site"),
            hostRoot,
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "sub-" + Guid.NewGuid().ToString("N")),
            Path.GetPathRoot(hostRoot)!,
        };

        var accepted = new List<string>();
        foreach (var candidate in candidates)
        {
            try
            {
                _ = await host.ExportAsync(overwrite: true, directory: candidate, cancellationToken: ct);
                accepted.Add(candidate);
            }
            catch (ArgumentException)
            {
                // Expected: the directory is protected.
            }
        }

        _ = await Assert.That(accepted).IsEmpty();
        _ = await Assert.That(Directory.Exists(Path.Combine(hostRoot, contentRoot))).IsFalse();
    }

    [Test]
    public async Task Export_CanceledToken_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: canceled.Token))
            .Throws<OperationCanceledException>();
    }
}
