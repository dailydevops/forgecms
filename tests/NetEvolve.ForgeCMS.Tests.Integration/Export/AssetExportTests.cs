namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class AssetExportTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static async Task SeedAsync(
        InMemoryAssetStore store,
        string path,
        string type = "image/png",
        byte[]? bytes = null,
        CancellationToken ct = default
    ) => _ = await store.SaveAsync(new AssetPath(path), new MemoryStream(bytes ?? Png), type, null, ct);

    private static Task<ExportHost> StartAsync(
        InMemoryAssetStore store,
        IReadOnlyList<SeedPage>? pages = null,
        Action<IServiceCollection, RoutingHostParts>? more = null,
        CancellationToken ct = default
    ) =>
        ExportHost.StartStandardAsync(
            pages: pages,
            configureServices: (s, p) =>
            {
                _ = s.AddSingleton<IAssetStore>(store);
                more?.Invoke(s, p);
            },
            cancellationToken: ct
        );

    private static string AllFiles(string root) =>
        string.Join('\n', Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));

    private static List<SeedPage> PagesWith(params SeedPage[] extra) => [.. StandardSite.Pages(), .. extra];

    private static string Out(ExportHost host, string address) =>
        Path.Combine(host.Output, address.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    [Test]
    public async Task Export_Media_IsWrittenAtItsAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/img/logo.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/media/img/logo.png");
        _ = await Assert.That(await File.ReadAllBytesAsync(Out(host, "/media/img/logo.png"), ct)).IsEquivalentTo(Png);
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_PageLocalFile_IsWrittenAtTheRouteIndexAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "pages/logo.png", ct: ct);
        await SeedAsync(store, "pages/docs/diagram.png", ct: ct);
        var pages = PagesWith(
            new SeedPage("pages/logo.png", "logo"),
            new SeedPage("pages/docs/index.md", "Docs", "x"),
            new SeedPage("pages/docs/diagram.png", "diagram")
        );
        await using var host = await StartAsync(store, pages, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/logo.png").And.Contains("/docs/diagram.png");
        _ = await Assert.That(File.Exists(Out(host, "/logo.png"))).IsTrue();
        _ = await Assert.That(File.Exists(Out(host, "/docs/diagram.png"))).IsTrue();
    }

    [Test]
    public async Task Export_PageLocalFileOfAMovedPage_FollowsThePermalink(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "pages/team/photo.png", ct: ct);
        var pages = PagesWith(
            new SeedPage("pages/team/index.md", "Team", "x", StandardSite.Meta(("permalink", "/crew"))),
            new SeedPage("pages/team/photo.png", "photo")
        );
        await using var host = await StartAsync(store, pages, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/crew/photo.png");
        _ = await Assert.That(File.Exists(Out(host, "/crew/photo.png"))).IsTrue();
        _ = await Assert.That(Directory.Exists(Out(host, "/team"))).IsFalse();
    }

    [Test]
    public async Task Export_FilesOfADraft_AreNeverExportedAndNothingRevealsThem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "pages/wip/plan.png", ct: ct);
        var pages = PagesWith(
            new SeedPage(
                "pages/wip/index.md",
                "WIP",
                "x",
                StandardSite.Meta(("draft", true), ("permalink", "/hidden"))
            ),
            new SeedPage("pages/wip/plan.png", "plan")
        );
        await using var host = await StartAsync(store, pages, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        var all = AllFiles(host.Output);
        _ = await Assert.That(all).DoesNotContain("plan").And.DoesNotContain("hidden").And.DoesNotContain("wip");
        var names = result.Exported.Concat(result.Skipped).Concat(result.Failed).Concat(host.Warnings);
        _ = await Assert.That(names.Any(n => n.Contains("hidden", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Export_FileTheRouteIndexDoesNotConfirm_IsSkippedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "pages/stray.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("pages/stray.png");
        _ = await Assert.That(File.Exists(Out(host, "/stray.png"))).IsFalse();
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("stray.png", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    [Arguments("media/a:b.png")]
    [Arguments("media/trailing.")]
    [Arguments("media/CON.png")]
    [Arguments("media/%2e%2e/x.png")]
    [Arguments("media/a%2fb.png")]
    [Arguments("media/.hidden.png")]
    public async Task Export_MediaWithARejectedAddress_IsSkippedAndNothingIsWritten(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, path, ct: ct);
        await SeedAsync(store, "media/ok.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        // The host has no MapStaticAssets(); its one warning entry is not about this file.
        _ = await Assert
            .That(result.Skipped.Where(s => !s.StartsWith("/_content", StringComparison.Ordinal)))
            .HasSingleItem();
        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(Directory.EnumerateFiles(Path.Combine(host.Output, "media"), "*", SearchOption.AllDirectories))
            .HasSingleItem();
    }

    [Test]
    [Arguments("media/x.png", "text/html")]
    [Arguments("media/x.png", "image/svg+xml")]
    [Arguments("media/x.png", "application/octet-stream")]
    [Arguments("media/page.html", "image/png")]
    [Arguments("media/vector.svg", "image/png")]
    [Arguments("media/app.js", "text/plain")]
    [Arguments("media/_headers", "text/plain")]
    public async Task Export_FileThatTheSiteDoesNotShowInline_IsSkippedWithAWarning(
        string path,
        string type,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, path, type, ct: ct);
        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Skipped).Contains("/" + path);
        _ = await Assert.That(File.Exists(Out(host, "/" + path))).IsFalse();
        _ = await Assert.That(host.Warnings.Any(w => w.Contains(path, StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_AssetColliding_WithAPageFileOrAnotherAsset_IsSkippedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/a", "application/pdf", ct: ct);
        await SeedAsync(store, "media/a/b.png", ct: ct);
        await SeedAsync(store, "pages/about", "application/pdf", ct: ct);
        await using var host = await StartAsync(
            store,
            null,
            (s, p) =>
            {
                var calls = 0;
                _ = s.AddSingleton<IContentRouteIndex>(
                    new WrappedIndex(p.Index)
                    {
                        // A misbehaving index claims the address of a page for a file, after the page was resolved.
                        OverrideResolve = a =>
                            a == "/about" && ++calls > 1
                                ? new PageAssetRoute(new AssetPath("pages/about"), false)
                                : null,
                    }
                );
            },
            ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        // The page file wins; the file at the page directory is skipped.
        _ = await Assert.That(result.Exported).Contains("/about");
        _ = await Assert.That(result.Skipped).Contains("pages/about");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "about", "index.html"))).IsTrue();
        // One of the two media files wins, the other is skipped; never both.
        _ = await Assert
            .That(result.Exported.Count(e => e.StartsWith("/media/a", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert
            .That(result.Skipped.Count(e => e.StartsWith("/media/a", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert.That(result.Failed).IsEmpty();
    }

    [Test]
    public async Task Export_AssetLargerThanTheLimit_IsFailedWithoutAFileAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/big.png", ct: ct);
        await SeedAsync(store, "media/small.png", ct: ct);
        var wrapped = new WrappedAssetStore(store)
        {
            OnGet = (p, h) =>
                p.Value == "media/big.png"
                    ? new AssetHandle(h.Info with { Length = StaticExporter.MaxFileBytes + 1 }, h.OpenReadAsync)
                    : null,
        };
        await using var host = await StartAsync(
            new InMemoryAssetStore(),
            more: (s, _) => s.AddSingleton<IAssetStore>(wrapped),
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/media/big.png");
        _ = await Assert.That(File.Exists(Out(host, "/media/big.png"))).IsFalse();
        _ = await Assert.That(result.Exported).Contains("/media/small.png");
    }

    [Test]
    public async Task Export_StreamLongerThanItsDeclaredLength_IsFailedAndLeavesNoPartialFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/liar.png", ct: ct);
        var wrapped = new WrappedAssetStore(store)
        {
            OnGet = (_, h) => new AssetHandle(h.Info, _ => ValueTask.FromResult<Stream>(new EndlessStream())),
        };
        await using var host = await StartAsync(
            new InMemoryAssetStore(),
            more: (s, _) => s.AddSingleton<IAssetStore>(wrapped),
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/media/liar.png");
        _ = await Assert.That(AllFiles(host.Output)).DoesNotContain("liar").And.DoesNotContain(".tmp");
    }

    [Test]
    public async Task Export_OneFailingAsset_DoesNotAbortTheExport(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/bad.png", ct: ct);
        await SeedAsync(store, "media/good.png", ct: ct);
        var wrapped = new WrappedAssetStore(store)
        {
            BeforeGet = p =>
            {
                if (p.Value == "media/bad.png")
                {
                    throw new IOException("boom\r\nforged");
                }
            },
        };
        await using var host = await StartAsync(
            new InMemoryAssetStore(),
            more: (s, _) => s.AddSingleton<IAssetStore>(wrapped),
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/media/bad.png");
        _ = await Assert.That(result.Exported).Contains("/media/good.png").And.Contains("/about");
    }

    [Test]
    public async Task Export_ListingFailure_IsFailedAndPagesAreStillWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var wrapped = new WrappedAssetStore(new InMemoryAssetStore())
        {
            OnList = (_, _) => throw new IOException("listing broke"),
        };
        await using var host = await StartAsync(
            new InMemoryAssetStore(),
            more: (s, _) => s.AddSingleton<IAssetStore>(wrapped),
            ct: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("media");
        _ = await Assert.That(result.Exported).Contains("/about");
    }

    [Test]
    public async Task Export_MoreAssetsThanOnePage_AreAllExported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        for (var i = 0; i < 205; i++)
        {
            await SeedAsync(store, $"media/f{i:000}.png", ct: ct);
        }

        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Exported.Count(e => e.StartsWith("/media/", StringComparison.Ordinal)))
            .IsEqualTo(205);
    }

    [Test]
    public async Task Export_CanceledWhileCopyingAnAsset_PropagatesAndLeavesNoFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/a.png", ct: ct);
        var wrapped = new WrappedAssetStore(store)
        {
            BeforeGet = _ =>
            {
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
            },
        };
        await using var host = await StartAsync(
            new InMemoryAssetStore(),
            more: (s, _) => s.AddSingleton<IAssetStore>(wrapped),
            ct: ct
        );

        _ = await Assert
            .That(() => host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(AllFiles(host.Output)).DoesNotContain("a.png").And.DoesNotContain(".tmp");
    }

    [Test]
    public async Task Export_SymbolicLinkedDirectoryInsideTheOutput_IsNeverFollowedForAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/img/a.png", ct: ct);
        await SeedAsync(store, "media/ok.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);
        var outside = Path.Combine(host.Work, "outside");
        _ = Directory.CreateDirectory(outside);
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "media"));
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Output, "media", "img"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/media/img/a.png");
        _ = await Assert.That(Directory.GetFileSystemEntries(outside)).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/media/ok.png");
    }

    [Test]
    public async Task Export_SymbolicLinkAsAssetTarget_IsFailedAndTheLinkTargetIsUntouched(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/a.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);
        var outside = Path.Combine(host.Work, "outside.txt");
        await File.WriteAllTextAsync(outside, "keep", ct);
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "media"));
        _ = File.CreateSymbolicLink(Path.Combine(host.Output, "media", "a.png"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(await File.ReadAllTextAsync(outside, ct)).IsEqualTo("keep");
        _ = await Assert.That(result.Failed).Contains("/media/a.png");
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_WithOverwrite_ReplacesAnAssetAndDeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/a.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);
        _ = Directory.CreateDirectory(Path.Combine(host.Output, "media"));
        await File.WriteAllTextAsync(Path.Combine(host.Output, "media", "a.png"), "old", ct);
        await File.WriteAllTextAsync(Path.Combine(host.Output, "media", "other.txt"), "keep", ct);

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();
        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/media/a.png");
        _ = await Assert.That(await File.ReadAllBytesAsync(Out(host, "/media/a.png"), ct)).IsEquivalentTo(Png);
        _ = await Assert.That(await File.ReadAllTextAsync(Out(host, "/media/other.txt"), ct)).IsEqualTo("keep");
    }

    [Test]
    public async Task Export_AssetPathInTheResult_IsSanitized(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryAssetStore();
        await SeedAsync(store, "media/line\nbreak:x.png", ct: ct);
        await using var host = await StartAsync(store, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Skipped.Concat(result.Failed).Any(e => e.Contains('\n', StringComparison.Ordinal)))
            .IsFalse();
        _ = await Assert.That(result.Skipped.Count).IsGreaterThan(0);
    }

    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            buffer.Clear();
            return buffer.Length;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
