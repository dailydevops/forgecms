namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class FlatFileAssetStoreTests
{
    private static IAssetStore StoreOf(FlatFileFixture fixture) => fixture.Services.GetRequiredService<IAssetStore>();

    private static Task<AssetInfo> SaveAsync(
        IAssetStore store,
        string path,
        string type = "image/png",
        string content = "data",
        AssetVersion? expected = null,
        CancellationToken ct = default
    ) =>
        store
            .SaveAsync(new AssetPath(path), new MemoryStream(Encoding.UTF8.GetBytes(content)), type, expected, ct)
            .AsTask();

    private static string Path(FlatFileFixture f, string relative) => System.IO.Path.Combine(f.Root, relative);

    private static bool Link(string link, string target, bool directory) =>
        FlatFileFixture.TryLink(link, target, directory);

    private sealed class LyingStream(int length) : Stream
    {
        private int _left = length;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => 1; // lies

        public override long Position { get; set; }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = Math.Min(count, _left);
            _left -= n;
            return n;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Test]
    public async Task Save_OutsideMedia_ThrowsInvalidAssetPathAndWritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);

        foreach (var path in new[] { "docs/a.png", "a.png", "Media/a.png", "mediax/a.png" })
        {
            _ = await Assert.That(async () => await SaveAsync(store, path, ct: ct)).Throws<InvalidAssetPathException>();
        }

        _ = await Assert.That(Directory.Exists(Path(fixture, "docs"))).IsFalse();
        _ = await Assert.That(File.Exists(Path(fixture, "a.png"))).IsFalse();
    }

    [Test]
    [Arguments("media/a.md")]
    [Arguments("media/a.MD")]
    [Arguments("media/a.Markdown")]
    [Arguments("media/a.yaml")]
    [Arguments("media/a.YML")]
    [Arguments("media/forgecms.YAML")]
    [Arguments("media/.hidden.png")]
    [Arguments("media/.dir/a.png")]
    [Arguments("media/a.png.meta.json")]
    [Arguments("media/a.png.Meta.JSON")]
    public async Task ForbiddenNames_AreNeverAddressable(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);
        var asset = new AssetPath(path);
        var full = Path(fixture, path);
        _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, "---\ntitle: x\n---\n", ct);

        _ = await Assert
            .That(async () => await store.SaveAsync(asset, new MemoryStream([1]), "image/png", null, ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert
            .That(async () => await store.DeleteAsync(asset, new AssetVersion("v"), ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert.That(await store.GetAsync(asset, ct)).IsNull();
        var list = await store.ListAsync(new AssetQuery(10), ct);
        _ = await Assert.That(list.TotalCount).IsEqualTo(0);
        _ = await Assert.That(await File.ReadAllTextAsync(full, ct)).IsEqualTo("---\ntitle: x\n---\n");
    }

    [Test]
    public async Task Save_NeverTouchesContentOrConfiguration(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "content");
        var store = StoreOf(fixture);

        foreach (var path in new[] { "docs/a.md", "forgecms.yaml" })
        {
            _ = await Assert.That(async () => await SaveAsync(store, path, ct: ct)).Throws<InvalidAssetPathException>();
        }

        _ = await Assert.That(fixture.Read("docs/a.md")).IsEqualTo("content");
        _ = await Assert.That(fixture.Read("forgecms.yaml")).IsEqualTo(FlatFileFixture.Config);
    }

    [Test]
    [Arguments("text/html")]
    [Arguments("TEXT/HTML; charset=utf-8")]
    [Arguments("application/xhtml+xml")]
    [Arguments("text/javascript")]
    [Arguments("application/javascript")]
    [Arguments("text/css")]
    [Arguments("image/svg+xml")]
    [Arguments("application/octet-stream")]
    public async Task Save_UnlistedMediaType_ThrowsArgumentExceptionAndWritesNothing(string type, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);

        _ = await Assert
            .That(async () => await SaveAsync(store, "media/logo.png", type, ct: ct))
            .Throws<ArgumentException>();

        _ = await Assert.That(Directory.Exists(Path(fixture, "media"))).IsFalse();
    }

    [Test]
    public async Task Save_ListedTypeWithParameters_StoresNormalizedTypeInCompanionFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);

        var saved = await SaveAsync(store, "media/note.bin", "TEXT/Plain; charset=utf-8", ct: ct);
        var loaded = await store.GetAsync(saved.Path, ct);

        _ = await Assert.That(saved.ContentType).IsEqualTo("text/plain");
        _ = await Assert.That(loaded!.Info.ContentType).IsEqualTo("text/plain");
        _ = await Assert.That(fixture.Read("media/note.bin.meta.json")).IsEqualTo("""{"contentType":"text/plain"}""");
    }

    [Test]
    public async Task Companion_IsNotAnAssetAndIsDeletedWithIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);
        var saved = await SaveAsync(store, "media/a.png", ct: ct);

        var list = await store.ListAsync(new AssetQuery(10), ct);
        _ = await Assert.That(list.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["media/a.png"]);
        _ = await Assert.That(await store.GetAsync(new AssetPath("media/a.png.meta.json"), ct)).IsNull();

        await store.DeleteAsync(saved.Path, saved.Version, ct);

        _ = await Assert.That(File.Exists(Path(fixture, "media/a.png"))).IsFalse();
        _ = await Assert.That(File.Exists(Path(fixture, "media/a.png.meta.json"))).IsFalse();
    }

    [Test]
    public async Task Get_HandPlacedFile_TakesTypeFromExtension(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/pic.PNG", "x");
        fixture.Write("media/blob.xyz", "x");
        fixture.Write("media/page.html", "<script>");
        var store = StoreOf(fixture);

        _ = await Assert
            .That((await store.GetAsync(new AssetPath("media/pic.PNG"), ct))!.Info.ContentType)
            .IsEqualTo("image/png");
        _ = await Assert
            .That((await store.GetAsync(new AssetPath("media/blob.xyz"), ct))!.Info.ContentType)
            .IsEqualTo("application/octet-stream");
        _ = await Assert
            .That((await store.GetAsync(new AssetPath("media/page.html"), ct))!.Info.ContentType)
            .IsEqualTo("application/octet-stream");
    }

    [Test]
    [Arguments("""{"contentType":"text/html"}""", "DisallowedMediaType")]
    [Arguments("""{"contentType":"image/svg+xml"}""", "DisallowedMediaType")]
    [Arguments("{not json", "InvalidCompanion")]
    [Arguments("""{"contentType":42}""", "InvalidCompanion")]
    [Arguments("[1]", "InvalidCompanion")]
    [Arguments("{}", "InvalidCompanion")]
    public async Task TamperedCompanion_IsIgnoredWithWarning(string json, string code, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "x");
        fixture.Write("media/a.png.meta.json", json);
        var store = StoreOf(fixture);

        var handle = await store.GetAsync(new AssetPath("media/a.png"), ct);

        _ = await Assert.That(handle!.Info.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains(code, StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task OversizedCompanion_IsNotParsedAndIgnoredWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("media/a.png", "x");
        fixture.Write(
            "media/a.png.meta.json",
            "{\"contentType\":\"text/plain\",\"pad\":\"" + new string('x', 5000) + "\"}"
        );
        var store = StoreOf(fixture);

        var handle = await store.GetAsync(new AssetPath("media/a.png"), ct);

        _ = await Assert.That(handle!.Info.ContentType).IsEqualTo("image/png");
        _ = await Assert
            .That(fixture.Warnings.Any(w => w.Contains("InvalidCompanion", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Save_ExceedingLimit_ThrowsAndLeavesNoFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var provider = LimitedProvider(fixture, 10);
        var store = provider.GetRequiredService<IAssetStore>();

        // The stream claims a Length of 1 but delivers 11 bytes.
        _ = await Assert
            .That(async () =>
                await store.SaveAsync(new AssetPath("media/big.png"), new LyingStream(11), "image/png", null, ct)
            )
            .Throws<ArgumentException>();
        using var exact = new LyingStream(10);
        var ok = await store.SaveAsync(new AssetPath("media/ok.png"), exact, "image/png", null, ct);

        _ = await Assert.That(ok.Length).IsEqualTo(10L);
        _ = await Assert
            .That(
                Directory
                    .GetFileSystemEntries(Path(fixture, "media"))
                    .Select(System.IO.Path.GetFileName)
                    .OfType<string>()
                    .Order()
                    .ToArray()
            )
            .IsEquivalentTo(["ok.png", "ok.png.meta.json"]);
    }

    [Test]
    public async Task Options_MaxAssetBytes_DefaultsToTenMegabytesAndMustBePositive()
    {
        using var fixture = new FlatFileFixture();
        _ = await Assert.That(new FlatFileOptions().MaxAssetBytes).IsEqualTo(10L * 1024 * 1024);
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging();
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = fixture.Root;
                o.MaxAssetBytes = 0;
            });
        using var provider = services.BuildServiceProvider();

        _ = await Assert
            .That(() => provider.GetRequiredService<IOptions<FlatFileOptions>>().Value)
            .Throws<OptionsValidationException>();
    }

    [Test]
    public async Task Symlinks_AreRefusedAndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("secret.png", "secret");
        fixture.Write("media/real.png", "real");
        if (
            !Link(Path(fixture, "media/link.png"), Path(outside, "secret.png"), directory: false)
            || !Link(Path(fixture, "media/dir"), outside.Root, directory: true)
        )
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var store = StoreOf(fixture);
        var list = await store.ListAsync(new AssetQuery(10), ct);

        _ = await Assert.That(list.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["media/real.png"]);
        _ = await Assert
            .That(fixture.Warnings.Count(w => w.Contains("SymbolicLink", StringComparison.Ordinal)))
            .IsEqualTo(2);
        _ = await Assert.That(await store.GetAsync(new AssetPath("media/link.png"), ct)).IsNull();
        _ = await Assert.That(await store.GetAsync(new AssetPath("media/dir/secret.png"), ct)).IsNull();
        _ = await Assert
            .That(async () => await SaveAsync(store, "media/link.png", ct: ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert
            .That(async () => await SaveAsync(store, "media/dir/new.png", ct: ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert
            .That(async () => await store.DeleteAsync(new AssetPath("media/link.png"), new AssetVersion("v"), ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert.That(File.Exists(Path(outside, "new.png"))).IsFalse();
        _ = await Assert.That(await File.ReadAllTextAsync(Path(outside, "secret.png"), ct)).IsEqualTo("secret");
    }

    [Test]
    public async Task SymlinkedCompanion_IsIgnoredWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("c.json", """{"contentType":"text/plain"}""");
        fixture.Write("media/a.png", "x");
        if (!Link(Path(fixture, "media/a.png.meta.json"), Path(outside, "c.json"), directory: false))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var handle = await StoreOf(fixture).GetAsync(new AssetPath("media/a.png"), ct);

        _ = await Assert.That(handle!.Info.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("SymbolicLink", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task MediaFolderThatIsALink_IsNotListedAndReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("a.png", "x");
        if (!Link(Path(fixture, "media"), outside.Root, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var list = await StoreOf(fixture).ListAsync(new AssetQuery(10), ct);

        _ = await Assert.That(list.TotalCount).IsEqualTo(0);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("SymbolicLink", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task PageLocalAssets_AreReadAndListedButNotWritable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/guide/index.md", "---\ntitle: G\n---\n");
        fixture.Write("docs/guide/diagram.png", "png");
        fixture.Write("docs/guide/data.yaml", "a: 1");
        fixture.Write("docs/guide/sub/deep.png", "deep");
        fixture.Write("docs/about.md", "---\ntitle: A\n---\n");
        fixture.Write("docs/pic.png", "beside a flat page");
        fixture.Write("media/m.png", "m");
        var store = StoreOf(fixture);
        var path = new AssetPath("docs/guide/diagram.png");

        var handle = await store.GetAsync(path, ct);
        var list = await store.ListAsync(new AssetQuery(10), ct);

        _ = await Assert.That(handle!.Info.ContentType).IsEqualTo("image/png");
        _ = await Assert
            .That(list.Items.Select(i => i.Path.Value).ToArray())
            .IsEquivalentTo(["docs/guide/diagram.png", "media/m.png"]);
        _ = await Assert.That(await store.GetAsync(new AssetPath("docs/guide/sub/deep.png"), ct)).IsNull();
        _ = await Assert.That(await store.GetAsync(new AssetPath("docs/pic.png"), ct)).IsNull();
        _ = await Assert.That(await store.GetAsync(new AssetPath("docs/guide/data.yaml"), ct)).IsNull();
        _ = await Assert.That(await store.GetAsync(new AssetPath("docs/guide/index.md"), ct)).IsNull();
        _ = await Assert
            .That(async () => await SaveAsync(store, "docs/guide/diagram.png", expected: handle.Info.Version, ct: ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert
            .That(async () => await store.DeleteAsync(path, handle.Info.Version, ct))
            .Throws<InvalidAssetPathException>();
        _ = await Assert.That(fixture.Read("docs/guide/diagram.png")).IsEqualTo("png");
    }

    [Test]
    public async Task AssetId_IsDerivedFromPathAndSurvivesNewStoreInstance(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var saved = await SaveAsync(StoreOf(fixture), "media/a.png", ct: ct);
        using var other = LimitedProvider(fixture, 100);

        var again = await other.GetRequiredService<IAssetStore>().GetAsync(saved.Path, ct);
        var renamed = await SaveAsync(StoreOf(fixture), "media/b.png", ct: ct);

        _ = await Assert.That(again!.Info.Id).IsEqualTo(saved.Id);
        _ = await Assert.That(renamed.Id).IsNotEqualTo(saved.Id);
    }

    [Test]
    public async Task Version_IsLowercaseHexSha256OfFileBytes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        var saved = await SaveAsync(StoreOf(fixture), "media/a.png", content: "hello", ct: ct);

        _ = await Assert
            .That(saved.Version.Value)
            .IsEqualTo(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("hello"))));
    }

    [Test]
    public async Task Save_WhenAssetWriteFails_RestoresPreviousCompanionAndLeavesNoOrphan(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);
        // The target is a directory, so the atomic move of the asset fails after the companion was written.
        _ = Directory.CreateDirectory(Path(fixture, "media/dir.png"));
        _ = Directory.CreateDirectory(Path(fixture, "media/dir2.png"));
        fixture.Write("media/dir2.png.meta.json", """{"contentType":"text/plain"}""");

        _ = await Assert.That(async () => await SaveAsync(store, "media/dir.png", ct: ct)).Throws<IOException>();
        _ = await Assert.That(async () => await SaveAsync(store, "media/dir2.png", ct: ct)).Throws<IOException>();

        _ = await Assert.That(File.Exists(Path(fixture, "media/dir.png.meta.json"))).IsFalse();
        _ = await Assert.That(fixture.Read("media/dir2.png.meta.json")).IsEqualTo("""{"contentType":"text/plain"}""");
    }

    [Test]
    public async Task List_FiltersByPrefixAndTypeAcrossMediaAndPageLocal(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/g/index.md", "---\ntitle: G\n---\n");
        fixture.Write("docs/g/a.png", "x");
        var store = StoreOf(fixture);
        _ = await SaveAsync(store, "media/b.png", ct: ct);
        _ = await SaveAsync(store, "media/c.txt", "text/plain", ct: ct);

        var png = await store.ListAsync(new AssetQuery(10, ContentType: "image/png"), ct);
        var docs = await store.ListAsync(new AssetQuery(10, PathPrefix: "docs/"), ct);

        _ = await Assert
            .That(png.Items.Select(i => i.Path.Value).ToArray())
            .IsEquivalentTo(["docs/g/a.png", "media/b.png"]);
        _ = await Assert.That(docs.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Rebuild_WithBrokenCollectionFolder_DoesNotThrowAndReports(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        if (!Link(Path(fixture, "docs"), outside.Root, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var list = await StoreOf(fixture).ListAsync(new AssetQuery(10), ct);

        _ = await Assert.That(list.TotalCount).IsEqualTo(0);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("Unreadable", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Cancellation_ThrowsBeforeAnyWork()
    {
        using var fixture = new FlatFileFixture();
        var store = StoreOf(fixture);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var path = new AssetPath("media/a.png");

        _ = await Assert.That(async () => await store.GetAsync(path, cts.Token)).Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await store.ListAsync(new AssetQuery(1), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await SaveAsync(store, "media/a.png", ct: cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await store.DeleteAsync(path, new AssetVersion("v"), cts.Token))
            .Throws<OperationCanceledException>();
    }

    private static ServiceProvider LimitedProvider(FlatFileFixture fixture, long max)
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging();
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = fixture.Root;
                o.MaxAssetBytes = max;
            });
        return services.BuildServiceProvider();
    }
}
