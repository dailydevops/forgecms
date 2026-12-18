namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Rendering;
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

    private const string ReloadTag = "/_forgecms/reload.js";

    [Test]
    public async Task Export_InDevelopmentWithHotReload_WritesNoReloadScript(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, environment: "Development");

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).IsNotEmpty();
        _ = await Assert.That(Tree(host.Output)).DoesNotContain(ReloadTag);
    }

    [Test]
    public async Task Export_WhileTheSiteServes_KeepsServedPagesAndCacheUnaffected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            cancellationToken: ct,
            environment: "Development",
            serve: true
        );
        using var client = host.App.GetTestServer().CreateClient();

        // Prime the page cache with the served (tagged) page, export, then serve again from the cache.
        var before = await client.GetStringAsync(new Uri("/", UriKind.Relative), ct);
        var result = await host.ExportAsync(cancellationToken: ct);
        var after = await client.GetStringAsync(new Uri("/about", UriKind.Relative), ct);
        var cached = await client.GetStringAsync(new Uri("/", UriKind.Relative), ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(Tree(host.Output)).DoesNotContain(ReloadTag);
        _ = await Assert.That(before).Contains(ReloadTag);
        _ = await Assert.That(after).Contains(ReloadTag);
        _ = await Assert.That(cached).IsEqualTo(before);
    }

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

    private static string AllFiles(string root) =>
        string.Join('\n', Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));

    [Test]
    public async Task Export_PageLargerThanTheLimit_IsFailedNotWrittenAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, _) =>
            s.AddScoped<IPageRenderer>(sp => new WrappedRenderer(ActivatorUtilities.CreateInstance<PageRenderer>(sp))
            {
                Override = t =>
                    t is ContentTarget { Route.Path.Value: "pages/about.md" }
                        ? new byte[StaticExporter.MaxFileBytes + 1]
                        : null,
            })
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/about");
        _ = await Assert.That(result.Exported).DoesNotContain("/about");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "about", "index.html"))).IsFalse();
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
    }

    [Test]
    public async Task Export_PageAtTheLimit_IsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, _) =>
            s.AddScoped<IPageRenderer>(sp => new WrappedRenderer(ActivatorUtilities.CreateInstance<PageRenderer>(sp))
            {
                Override = t =>
                    t is ContentTarget { Route.Path.Value: "pages/about.md" }
                        ? new byte[StaticExporter.MaxFileBytes]
                        : null,
            })
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/about");
        _ = await Assert
            .That(new FileInfo(Path.Combine(host.Output, "about", "index.html")).Length)
            .IsEqualTo(StaticExporter.MaxFileBytes);
    }

    [Test]
    public async Task Export_ItemOwningAPagingAddress_WinsAndTheOverviewPageIsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new("pages/owner.md", "Owner of page two", "x", StandardSite.Meta(("permalink", "/posts/page/2"))),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/posts/page/2");
        _ = await Assert.That(result.Exported.Count(e => e == "/posts/page/2")).IsEqualTo(1);
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(host.Output, "posts", "page", "2", "index.html"), ct))
            .Contains("Owner of page two");
        _ = await Assert.That(result.Exported).Contains("/posts/page/3");
        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(host.Warnings.Any(w => w.Contains("a content item owns this address", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Export_StoreFailureForOneCollection_IsFailedAndTheOtherCollectionContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentStore>(
                new WrappedStore(p.Store)
                {
                    BeforeQuery = q =>
                    {
                        if (q.Collection == "posts" && q.Folder is null)
                        {
                            throw new InvalidOperationException("store down");
                        }
                    },
                }
            )
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("posts");
        _ = await Assert.That(result.Exported).Contains("/about");
        _ = await Assert.That(result.Exported).DoesNotContain("/posts/post-1");
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "posts", "post-1"))).IsFalse();
        // The overview of the failed collection is still attempted.
        _ = await Assert.That(result.Exported).Contains("/posts/");
        _ = await Assert
            .That(host.Warnings.Any(w => w.Contains("Export of 'posts' failed", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Export_StoreFailureInTheOverviewQuery_IsFailedAndNothingIsWrittenForIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentRouteIndex>(
                new WrappedIndex(p.Index)
                {
                    BeforeListed = folder =>
                    {
                        if (folder is not null)
                        {
                            throw new IOException("overview query failed");
                        }
                    },
                }
            )
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("posts");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "posts", "index.html"))).IsFalse();
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
    }

    [Test]
    public async Task Export_IndexFailureForOneItem_IsFailedWithASanitizedNameAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var evil = "pages/evil\r\nFORGED\u001b[31m.md";
        var pages = new List<SeedPage>(StandardSite.Pages()) { new(evil, "Evil", "x") };
        await using var host = await ExportHost.StartStandardAsync(
            pages: pages,
            cancellationToken: ct,
            configureServices: (s, p) =>
                s.AddSingleton<IContentRouteIndex>(
                    new WrappedIndex(p.Index)
                    {
                        BeforeAddress = path =>
                        {
                            if (path.Value.StartsWith("pages/evil", StringComparison.Ordinal))
                            {
                                throw new InvalidOperationException("index down");
                            }
                        },
                    }
                )
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        // The sitemap lists every item through the same index, so it fails with the page; the feeds never reach the page.
        _ = await Assert
            .That(result.Failed.Where(f => !f.StartsWith("/sitemap", StringComparison.Ordinal)))
            .HasSingleItem();
        var name = result.Failed.Single(f => f.Contains("evil", StringComparison.Ordinal));
        _ = await Assert.That(name.Any(char.IsControl)).IsFalse();
        _ = await Assert.That(name).Contains("pages/evil");
        _ = await Assert.That(result.Exported).Contains("/about");
        var warnings = host.Warnings.Where(w => w.Contains("evil", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(warnings).IsNotEmpty();
        _ = await Assert.That(warnings.Any(w => w.Any(char.IsControl))).IsFalse();
    }

    [Test]
    public async Task Export_RendererFailureForOnePage_IsFailedWithoutAFileAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, _) =>
            s.AddScoped<IPageRenderer>(sp => new WrappedRenderer(ActivatorUtilities.CreateInstance<PageRenderer>(sp))
            {
                Override = t =>
                    t is ContentTarget { Route.Path.Value: "pages/about.md" }
                        ? throw new ContentNotFoundException(new ContentPath("pages/about.md"))
                        : null,
            })
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/about");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "about", "index.html"))).IsFalse();
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
    }

    [Test]
    public async Task Export_OperationCanceledWithoutACanceledToken_IsFailedNotPropagated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentStore>(
                new WrappedStore(p.Store)
                {
                    BeforeQuery = q =>
                    {
                        if (q.Collection == "posts" && q.Folder is null)
                        {
                            throw new OperationCanceledException("a timeout of the store, not of the caller");
                        }
                    },
                }
            )
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("posts");
        _ = await Assert.That(result.Exported).Contains("/about");
    }

    [Test]
    public async Task Export_CanceledWhileRunning_StopsAndPropagates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentStore>(
                new WrappedStore(p.Store)
                {
                    BeforeQuery = q =>
                    {
                        if (q.Collection == "posts")
                        {
                            cts.Cancel();
                            cts.Token.ThrowIfCancellationRequested();
                        }
                    },
                }
            )
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(AllFiles(host.Output)).DoesNotContain("posts");
    }

    [Test]
    public async Task Export_StoreWithMoreThanOnePageOfItems_ReadsEveryPageAndStopsOnAnEmptyOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var seen = new List<int>();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentStore>(
                new WrappedStore(p.Store)
                {
                    OnQuery = (q, r) =>
                    {
                        if (q.Collection != "pages" || q.Folder is not null)
                        {
                            return null;
                        }

                        seen.Add(q.Page);
                        // Claims far more items than exist; page 2 has none.
                        return new PagedResult<ContentItem>(
                            q.Page == 1 ? r.Items : [],
                            CollectionDefinition.MaxPageSize * 3,
                            q.Page,
                            q.PageSize
                        );
                    },
                }
            )
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(seen).IsEquivalentTo([1, 2]);
        _ = await Assert.That(result.Exported.Count(e => e == "/about")).IsEqualTo(1);
    }

    [Test]
    public async Task Export_ContentRootBehindASymbolicLinkedAncestor_IsRefusedAndNothingIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var content = Path.Combine(Path.GetTempPath(), "forgecms-export-content-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(content);
        try
        {
            await using var host = await ExportHost.StartStandardAsync(
                configuration: new Dictionary<string, string?> { ["ForgeCms:ContentRoot"] = content },
                cancellationToken: ct
            );
            var link = Path.Combine(host.Work, "link");
            _ = Directory.CreateSymbolicLink(link, content);

            // The output lies inside the content root only through the linked ancestor.
            _ = await Assert
                .That(() =>
                    host.ExportAsync(overwrite: true, directory: Path.Combine(link, "site"), cancellationToken: ct)
                )
                .Throws<ArgumentException>();
            // The content root itself, reached through the link, is refused as well.
            _ = await Assert
                .That(() => host.ExportAsync(overwrite: true, directory: link, cancellationToken: ct))
                .Throws<ArgumentException>();

            _ = await Assert.That(Directory.GetFileSystemEntries(content)).IsEmpty();
        }
        finally
        {
            Directory.Delete(content, true);
        }
    }

    [Test]
    public async Task Export_StoredItemWithoutAnIndexAddress_IsSkippedWithoutWritingAFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        // The store knows an item that the index does not (out of sync).
        _ = await host.Parts.Store.SaveAsync(
            new ContentItem
            {
                Id = new ContentId(Guid.NewGuid()),
                Collection = "pages",
                Path = new ContentPath("pages/ghost.md"),
                Title = "Ghost",
                Body = "boo",
            },
            null,
            ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("pages/ghost.md");
        _ = await Assert.That(AllFiles(host.Output)).DoesNotContain("ghost");
        _ = await Assert.That(Tree(host.Output)).DoesNotContain("Ghost");
        _ = await Assert.That(result.Exported).Contains("/about");
    }

    [Test]
    public async Task Export_TwoItemsWithTheSamePermalink_NeverWriteAMixedFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new("pages/one.md", "First", "x", StandardSite.Meta(("permalink", "/same"))),
            new("pages/two.md", "Second", "x", StandardSite.Meta(("permalink", "/same"))),
        };
        await using var host = await ExportHost.StartStandardAsync(pages: pages, cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        // The index voids a conflicting permalink; at most one page may be written for it.
        _ = await Assert.That(result.Exported.Count(e => e == "/same")).IsLessThanOrEqualTo(1);
        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/about");
    }

    [Test]
    public async Task Export_SymbolicLinkAsTargetFile_IsFailedAndTheLinkTargetIsUntouched(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var outside = Path.Combine(host.Work, "outside.txt");
        await File.WriteAllTextAsync(outside, "keep", ct);
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "about"));
        _ = File.CreateSymbolicLink(Path.Combine(host.Output, "about", "index.html"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(await File.ReadAllTextAsync(outside, ct)).IsEqualTo("keep");
        _ = await Assert.That(new FileInfo(Path.Combine(host.Output, "about", "index.html")).LinkTarget).IsNotNull();
        _ = await Assert.That(result.Failed).Contains("/about");
        _ = await Assert.That(result.Exported).Contains("/posts/post-1");
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_CanceledWhileResolvingAnItem_Propagates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentRouteIndex>(
                new WrappedIndex(p.Index)
                {
                    BeforeAddress = _ =>
                    {
                        cts.Cancel();
                        cts.Token.ThrowIfCancellationRequested();
                    },
                }
            )
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(AllFiles(host.Output)).IsEmpty();
    }

    [Test]
    public async Task Export_CanceledWhileRenderingAPage_PropagatesAndWritesNoFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, _) =>
            s.AddScoped<IPageRenderer>(sp => new WrappedRenderer(ActivatorUtilities.CreateInstance<PageRenderer>(sp))
            {
                Override = _ =>
                {
                    cts.Cancel();
                    cts.Token.ThrowIfCancellationRequested();
                    return null;
                },
            })
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(AllFiles(host.Output)).IsEmpty();
    }

    [Test]
    public async Task Export_CanceledWhileQueryingAnOverview_Propagates(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct, configureServices: (s, p) =>
            s.AddSingleton<IContentRouteIndex>(
                new WrappedIndex(p.Index)
                {
                    BeforeListed = folder =>
                    {
                        if (folder is not null)
                        {
                            cts.Cancel();
                            cts.Token.ThrowIfCancellationRequested();
                        }
                    },
                }
            )
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Export_AddressesDifferingOnlyInCase_WithCaseInsensitiveFiles_WriteOnceAndWarn(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(StandardSite.Pages())
        {
            new("pages/shout.md", "Shout", "x", StandardSite.Meta(("permalink", "/About"))),
        };
        await using var host = await ExportHost.StartStandardAsync(
            pages: pages,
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

        var skipped = result.Skipped.Single(a => string.Equals(a, "/About", StringComparison.OrdinalIgnoreCase));
        _ = await Assert
            .That(result.Exported.Concat(result.Skipped).Count(a => a is "/About" or "/about"))
            .IsEqualTo(2);
        _ = await Assert.That(result.Exported.Any(a => string.Equals(a, skipped, StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("already written", StringComparison.Ordinal))).IsTrue();
        var kept = await File.ReadAllTextAsync(Path.Combine(host.Output, "about", "index.html"), ct);
        _ = await Assert.That(kept).Contains(skipped == "/About" ? "About us" : "Shout");
    }
}
