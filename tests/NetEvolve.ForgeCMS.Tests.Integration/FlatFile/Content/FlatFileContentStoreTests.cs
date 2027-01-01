namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.FlatFile.Content;

public class FlatFileContentStoreTests
{
    private static ContentPath P(string value) => new(value);

    private static ContentItem Item(string path, string title = "T", string collection = "docs") =>
        new()
        {
            Id = ContentId.New(),
            Collection = collection,
            Path = P(path),
            Title = title,
        };

    [Test]
    public async Task Save_InAbsoluteRootOutsideRepository_WritesFileThere(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        _ = await fixture.Store.SaveAsync(Item("docs/a.md") with { Body = "text" }, null, cancellationToken);

        _ = await Assert
            .That(
                Path.GetFullPath(fixture.Root)
                    .StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.Ordinal)
            )
            .IsTrue();
        _ = await Assert.That(fixture.Read("docs/a.md")).Contains("title: T").And.Contains("text");
    }

    [Test]
    public async Task TraversalAndAbsolutePaths_AreRejectedBeforeAnyStoreAccess()
    {
        _ = await Assert.That(() => P("../x.md")).Throws<InvalidContentPathException>();
        _ = await Assert.That(() => P("docs/../../x.md")).Throws<InvalidContentPathException>();
        _ = await Assert.That(() => P("/etc/x.md")).Throws<InvalidContentPathException>();
        _ = await Assert.That(() => P("C:\\x.md")).Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Save_StaleVersion_ThrowsConflictAndLeavesFileUnchanged(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var store = fixture.Store;
        var first = await store.SaveAsync(Item("docs/a.md"), null, cancellationToken);
        var second = await store.SaveAsync(first with { Title = "Second" }, first.Version, cancellationToken);
        var before = fixture.Read("docs/a.md");

        _ = await Assert
            .That(async () => await store.SaveAsync(first with { Title = "Third" }, first.Version, cancellationToken))
            .Throws<ContentConflictException>();

        _ = await Assert.That(fixture.Read("docs/a.md")).IsEqualTo(before);
        _ = await Assert
            .That((await store.GetAsync(second.Path, cancellationToken))!.Version)
            .IsEqualTo(second.Version);
    }

    [Test]
    public async Task Save_FileChangedOnDiskSinceRead_ThrowsConflict(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var saved = await fixture.Store.SaveAsync(Item("docs/a.md"), null, cancellationToken);
        fixture.Write("docs/a.md", "---\ntitle: Edited elsewhere\n---\n");

        _ = await Assert
            .That(async () => await fixture.Store.SaveAsync(saved, saved.Version, cancellationToken))
            .Throws<ContentConflictException>();
        _ = await Assert
            .That(async () => await fixture.Store.DeleteAsync(saved.Path, saved.Version!.Value, cancellationToken))
            .Throws<ContentConflictException>();
    }

    [Test]
    public async Task Version_IsLowercaseHexSha256OfFileBytes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        var saved = await fixture.Store.SaveAsync(Item("docs/a.md"), null, cancellationToken);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fixture.Read("docs/a.md"))));
        _ = await Assert.That(saved.Version!.Value.Value).IsEqualTo(expected);
    }

    [Test]
    public async Task Id_FromFrontMatter_IsUsedAndNotPartOfMetadata(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        fixture.Write("docs/a.md", $"---\nid: {id}\ntitle: A\nextra: 1\n---\nBody\n");

        var item = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);

        _ = await Assert.That(item!.Id.Value).IsEqualTo(id);
        _ = await Assert.That(item.Metadata.ContainsKey("id")).IsFalse();
        _ = await Assert.That(item.Body).IsEqualTo("Body\n");
    }

    [Test]
    public async Task Id_WithoutKey_IsDerivedFromPathStableAndFileIsNotModified(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        const string Text = "---\ntitle: A\n---\nBody\n";
        fixture.Write("docs/a.md", Text);
        fixture.Write("docs/b.md", Text);

        var a1 = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);
        var b = await fixture.Store.GetAsync(P("docs/b.md"), cancellationToken);
        _ = fixture.Store.Rebuild();
        var a2 = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);

        _ = await Assert.That(a1!.Id).IsEqualTo(a2!.Id);
        _ = await Assert.That(a1.Id).IsNotEqualTo(b!.Id);
        _ = await Assert.That(fixture.Read("docs/a.md")).IsEqualTo(Text);
    }

    [Test]
    public async Task Save_WritesIdOnlyWhenItDiffersFromThePathDerivedId(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        var loaded = (await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken))!;

        _ = await fixture.Store.SaveAsync(loaded with { Title = "A2" }, loaded.Version, cancellationToken);
        var withoutId = fixture.Read("docs/a.md");
        var created = await fixture.Store.SaveAsync(Item("docs/b.md"), null, cancellationToken);

        _ = await Assert.That(withoutId).DoesNotContain("id:");
        _ = await Assert.That(fixture.Read("docs/b.md")).Contains($"id: {created.Id.Value}");
        _ = await Assert
            .That((await fixture.Store.GetAsync(created.Path, cancellationToken))!.Id)
            .IsEqualTo(created.Id);
    }

    [Test]
    public async Task Save_KeepsMetadataAndTypedFields_ThroughRoundTrip(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var item = Item("docs/a.md") with
        {
            Date = new DateTimeOffset(2027, 1, 15, 10, 30, 0, TimeSpan.FromHours(1)),
            Order = 4,
            Draft = true,
            Metadata = new Dictionary<string, object?>
            {
                ["permalink"] = "/x",
                ["title"] = "ignored duplicate",
                ["tags"] = new List<object?> { "a" },
            },
        };

        var saved = await fixture.Store.SaveAsync(item, null, cancellationToken);
        var loaded = (await fixture.Store.GetAsync(saved.Path, cancellationToken))!;

        _ = await Assert.That(loaded.Date).IsEqualTo(item.Date);
        _ = await Assert.That(loaded.Order).IsEqualTo(4);
        _ = await Assert.That(loaded.Draft).IsTrue();
        _ = await Assert.That(loaded.Metadata["permalink"]).IsEqualTo("/x");
        _ = await Assert.That(loaded.Title).IsEqualTo("T");
    }

    [Test]
    public async Task Save_OutsideEveryCollection_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        _ = await Assert
            .That(async () =>
                await fixture.Store.SaveAsync(Item("other/a.md", collection: "other"), null, cancellationToken)
            )
            .Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await fixture.Store.SaveAsync(Item("a.md"), null, cancellationToken))
            .Throws<ArgumentException>();
        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, "other", "a.md"))).IsFalse();
    }

    [Test]
    [Arguments("docs/a.txt")]
    [Arguments("docs/a.MD")]
    [Arguments("docs/.hidden/a.md")]
    public async Task NonContentPaths_AreNotFoundAndNotWritable(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        _ = await Assert.That(await fixture.Store.GetAsync(P(path), cancellationToken)).IsNull();
        _ = await Assert
            .That(async () => await fixture.Store.SaveAsync(Item(path), null, cancellationToken))
            .Throws<InvalidContentPathException>();
        _ = await Assert
            .That(async () => await fixture.Store.DeleteAsync(P(path), new ContentVersion("v"), cancellationToken))
            .Throws<InvalidContentPathException>();
    }

    [Test]
    public async Task Delete_PathOutsideEveryCollection_ThrowsNotFound(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("other/a.md", "x");

        _ = await Assert
            .That(async () =>
                await fixture.Store.DeleteAsync(P("other/a.md"), new ContentVersion("v"), cancellationToken)
            )
            .Throws<ContentNotFoundException>();
        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, "other", "a.md"))).IsTrue();
    }

    [Test]
    public async Task Scan_BrokenFiles_AreSkippedWithWarningAndPosition(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/ok.md", "---\ntitle: Ok\n---\n");
        fixture.Write("docs/yaml.md", "---\ntitle: A\nbad: [1, 2\n---\n");
        fixture.Write("docs/type.md", "---\ntitle: A\ndate: yesterday\n---\n");
        fixture.Write("docs/open.md", "---\ntitle: A\n");

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["docs/ok.md"]);
        var warnings = fixture.Warnings.ToArray();
        _ = await Assert
            .That(
                warnings.Any(w =>
                    w.Contains("InvalidFrontMatter", StringComparison.Ordinal)
                    && w.Contains("'docs/type.md'", StringComparison.Ordinal)
                    && w.Contains("line 3", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        _ = await Assert
            .That(warnings.Count(w => w.Contains("InvalidFrontMatter", StringComparison.Ordinal)))
            .IsEqualTo(3);
    }

    [Test]
    public async Task Scan_MissingTitle_UsesDefaultTitleOfTheLookup(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/getting-started.md", "no front matter");
        fixture.Write("docs/guide/index.md", "---\norder: 1\n---\n");

        var items = (await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken)).Items;

        _ = await Assert
            .That(items.Single(i => i.Path.Value == "docs/getting-started.md").Title)
            .IsEqualTo("Getting started");
        _ = await Assert.That(items.Single(i => i.Path.Value == "docs/guide/index.md").Title).IsEqualTo("Guide");
        _ = await Assert
            .That((await fixture.Store.GetAsync(P("docs/getting-started.md"), cancellationToken))!.Title)
            .IsEqualTo("Getting started");
    }

    [Test]
    public async Task Scan_IgnoredHiddenFiles_NonMarkdownAndLookupWarnings(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/.hidden/a.md", "x");
        fixture.Write("docs/pic.png", "x");
        fixture.Write("docs/about.md", "---\ntitle: Flat\n---\n");
        fixture.Write("docs/about/index.md", "---\ntitle: Folder\n---\n");

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("IgnoredPage", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Scan_DuplicateSlug_WarnsAndStillServesTheFiles(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("blog/2027-01-01-hello.md", "---\ntitle: One\n---\n");
        fixture.Write("blog/2027-02-02-hello.md", "---\n---\n");

        var result = await fixture.Store.QueryAsync(new ContentQuery("blog", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
        _ = await Assert
            .That(fixture.Warnings.Any(w => w.Contains("DuplicateRoute", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Scan_MissingCollectionFolder_WarnsAndDoesNotCrash(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
        _ = await Assert
            .That(fixture.Warnings.Count(w => w.Contains("MissingFolder", StringComparison.Ordinal)))
            .IsEqualTo(2);
    }

    [Test]
    public async Task Scan_NestedCollectionFolder_BelongsToTheInnerCollection(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(
            "site:\n  title: T\n  baseUrl: https://example.org\ncollections:\n"
                + "  - name: docs\n    folder: docs\n    urlPattern: /docs/{path}\n    defaultSlot: P\n"
                + "  - name: api\n    folder: docs/api\n    urlPattern: /api/{path}\n    defaultSlot: P\n"
        );
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        fixture.Write("docs/api/b.md", "---\ntitle: B\n---\n");

        var docs = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);
        var api = await fixture.Store.QueryAsync(new ContentQuery("api", 10), cancellationToken);

        _ = await Assert.That(docs.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["docs/a.md"]);
        _ = await Assert.That(api.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["docs/api/b.md"]);
        _ = await Assert
            .That(async () =>
                await fixture.Store.SaveAsync(Item("docs/api/c.md", collection: "docs"), null, cancellationToken)
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Scan_FileNameWithBackslash_IsReportedAsInvalidPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("Windows cannot create a file name with a backslash.");
        }

        using var fixture = new FlatFileFixture();
        fixture.Write("docs/ok.md", "x");
        await File.WriteAllTextAsync(Path.Combine(fixture.Root, "docs", "a\\b.md"), "x", cancellationToken);

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("InvalidPath", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Scan_UnreadableFile_IsReportedAndSkipped(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            Skip.Test("File permissions cannot make a file unreadable here.");
            return;
        }

        using var fixture = new FlatFileFixture();
        fixture.Write("docs/ok.md", "x");
        fixture.Write("docs/locked.md", "x");
        File.SetUnixFileMode(Path.Combine(fixture.Root, "docs", "locked.md"), UnixFileMode.None);

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("Unreadable", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Symlinks_BelowTheRoot_AreNotIndexedAndRefusedOnReadAndWrite(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("secret.md", "---\ntitle: Secret\n---\n");
        fixture.Write("docs/real.md", "---\ntitle: Real\n---\n");
        if (
            !FlatFileFixture.TryLink(
                Path.Combine(fixture.Root, "docs", "link.md"),
                Path.Combine(outside.Root, "secret.md"),
                directory: false
            ) || !FlatFileFixture.TryLink(Path.Combine(fixture.Root, "docs", "dir"), outside.Root, directory: true)
        )
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var store = fixture.Store;
        var result = await store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.Items.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["docs/real.md"]);
        _ = await Assert
            .That(
                // Only the store's own scan: the background link check builds the asset store, which logs the links too.
                fixture.Warnings.Count(w => w.StartsWith("Content problem SymbolicLink ", StringComparison.Ordinal))
            )
            .IsEqualTo(2);
        _ = await Assert
            .That(async () => await store.GetAsync(P("docs/link.md"), cancellationToken))
            .Throws<InvalidContentPathException>();
        _ = await Assert
            .That(async () => await store.GetAsync(P("docs/dir/secret.md"), cancellationToken))
            .Throws<InvalidContentPathException>();
        _ = await Assert
            .That(async () => await store.SaveAsync(Item("docs/link.md"), null, cancellationToken))
            .Throws<InvalidContentPathException>();
        _ = await Assert
            .That(async () => await store.SaveAsync(Item("docs/dir/new.md"), null, cancellationToken))
            .Throws<InvalidContentPathException>();
        _ = await Assert
            .That(async () =>
                await store.DeleteAsync(P("docs/dir/secret.md"), new ContentVersion("v"), cancellationToken)
            )
            .Throws<InvalidContentPathException>();
        _ = await Assert.That(File.Exists(Path.Combine(outside.Root, "new.md"))).IsFalse();
        _ = await Assert.That(outside.Read("secret.md")).Contains("Secret");
    }

    [Test]
    public async Task Symlink_AsCollectionFolder_IsReportedAndSkipped(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var outside = new FlatFileFixture();
        outside.Write("a.md", "x");
        if (!FlatFileFixture.TryLink(Path.Combine(fixture.Root, "docs"), outside.Root, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var result = await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("SymbolicLink", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Root_BeingASymlink_IsResolvedOnceAndWorks(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var real = new FlatFileFixture();
        real.Write("docs/a.md", "---\ntitle: A\n---\n");
        using var holder = new FlatFileFixture();
        var link = Path.Combine(holder.Root, "current");
        if (!FlatFileFixture.TryLink(link, real.Root, directory: true))
        {
            Skip.Test("The platform cannot create symbolic links.");
        }

        var guard = new PathGuard(link);
        using var store = new FlatFileContentStore(
            guard,
            new FixedConfiguration(real),
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentStore>.Instance
        );

        _ = await Assert.That((await store.GetAsync(P("docs/a.md"), cancellationToken))!.Title).IsEqualTo("A");
    }

    [Test]
    public async Task Get_FileVanishedOrBrokenAfterScan_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/gone.md", "x");
        fixture.Write("docs/broken.md", "x");
        _ = fixture.Store.Rebuild();
        File.Delete(Path.Combine(fixture.Root, "docs", "gone.md"));
        fixture.Write("docs/broken.md", "---\ndate: nope\n---\n");

        _ = await Assert.That(await fixture.Store.GetAsync(P("docs/gone.md"), cancellationToken)).IsNull();
        _ = await Assert.That(await fixture.Store.GetAsync(P("docs/broken.md"), cancellationToken)).IsNull();
        _ = await Assert
            .That(fixture.Warnings.Any(w => w.Contains("InvalidFrontMatter", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task Rebuild_PicksUpExternalChanges_AndFailedRebuildKeepsTheOldSnapshot(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\n");
        var provider = new SwitchableConfiguration(fixture);
        using var store = new FlatFileContentStore(
            new PathGuard(fixture.Root),
            provider,
            Options.Create(new FlatFileOptions()),
            NullLogger<FlatFileContentStore>.Instance
        );
        fixture.Write("docs/b.md", "---\ntitle: B\n---\n");

        var applied = store.Rebuild();
        provider.Broken = true;
        var failed = store.Rebuild();
        var result = await store.QueryAsync(new ContentQuery("docs", 10), cancellationToken);

        _ = await Assert.That(applied).IsTrue();
        _ = await Assert.That(failed).IsFalse();
        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
    }

    [Test]
    public async Task Query_ReturnsItemsWithoutBody_GetReturnsBody(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var saved = await fixture.Store.SaveAsync(Item("docs/a.md") with { Body = "text" }, null, cancellationToken);

        var queried = (await fixture.Store.QueryAsync(new ContentQuery("docs", 10), cancellationToken)).Items.Single();

        _ = await Assert.That(queried.Body).IsEmpty();
        _ = await Assert.That(saved.Body).IsEqualTo("text");
        _ = await Assert.That((await fixture.Store.GetAsync(saved.Path, cancellationToken))!.Body).IsEqualTo("text");
    }

    [Test]
    public async Task Delete_RemovesFileAndIndexEntry(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var saved = await fixture.Store.SaveAsync(Item("docs/a.md"), null, cancellationToken);

        await fixture.Store.DeleteAsync(saved.Path, saved.Version!.Value, cancellationToken);

        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, "docs", "a.md"))).IsFalse();
        _ = await Assert.That(await fixture.Store.GetAsync(saved.Path, cancellationToken)).IsNull();
    }

    [Test]
    public async Task Constructor_NullArguments_Throw()
    {
        using var fixture = new FlatFileFixture();
        var options = Options.Create(new FlatFileOptions());
        var logger = NullLogger<FlatFileContentStore>.Instance;
        var provider = new FixedConfiguration(fixture);
        var guard = new PathGuard(fixture.Root);

        _ = await Assert
            .That(() => new FlatFileContentStore(null!, provider, options, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentStore(guard, null!, options, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentStore(guard, provider, null!, logger))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => new FlatFileContentStore(guard, provider, options, null!))
            .Throws<ArgumentNullException>();
    }

    private sealed class FixedConfiguration(FlatFileFixture fixture) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            ((ISiteConfigurationProvider)fixture.Services.GetService(typeof(ISiteConfigurationProvider))!).Current;
    }

    private sealed class SwitchableConfiguration(FlatFileFixture fixture) : ISiteConfigurationProvider
    {
        private readonly SiteConfiguration _current = (
            (ISiteConfigurationProvider)fixture.Services.GetService(typeof(ISiteConfigurationProvider))!
        ).Current;

        public bool Broken { get; set; }

        public SiteConfiguration Current => Broken ? throw new InvalidOperationException("broken") : _current;
    }

    [Test]
    public async Task Save_OwnerId_IsWrittenAsOwnerKeyAndLiftedOutOfMetadata(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        var saved = await fixture.Store.SaveAsync(
            Item("docs/a.md") with
            {
                OwnerId = "user-1",
            },
            null,
            cancellationToken
        );
        var loaded = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);

        _ = await Assert.That(fixture.Read("docs/a.md")).Contains("owner: user-1");
        _ = await Assert.That(saved.OwnerId).IsEqualTo("user-1");
        _ = await Assert.That(loaded!.OwnerId).IsEqualTo("user-1");
        _ = await Assert.That(loaded.Metadata.ContainsKey("owner")).IsFalse();
    }

    [Test]
    public async Task Save_OwnerEntryInMetadata_IsNotWritten(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        var forged = Item("docs/a.md") with { Metadata = new Dictionary<string, object?> { ["owner"] = "intruder" } };

        _ = await fixture.Store.SaveAsync(forged, null, cancellationToken);

        _ = await Assert.That(fixture.Read("docs/a.md")).DoesNotContain("owner");
        _ = await Assert.That((await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken))!.OwnerId).IsNull();
    }

    [Test]
    public async Task Save_LastModifiedById_IsNotWritten(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        _ = await fixture.Store.SaveAsync(
            Item("docs/a.md") with
            {
                LastModifiedById = "user-1",
            },
            null,
            cancellationToken
        );

        _ = await Assert.That(fixture.Read("docs/a.md")).DoesNotContain("user-1").And.DoesNotContain("modified");
        _ = await Assert
            .That((await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken))!.LastModifiedById)
            .IsNull();
    }

    [Test]
    public async Task Save_InvalidOwnerId_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();

        _ = await Assert
            .That(async () =>
                await fixture.Store.SaveAsync(Item("docs/a.md") with { OwnerId = "a b" }, null, cancellationToken)
            )
            .Throws<ArgumentException>();
        _ = await Assert.That(File.Exists(Path.Combine(fixture.Root, "docs/a.md"))).IsFalse();
    }

    [Test]
    public async Task Read_FileWithoutOwner_HasNoOwnerId(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\n---\nBody\n");

        var loaded = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);

        _ = await Assert.That(loaded!.OwnerId).IsNull();
        _ = await Assert.That(fixture.Warnings.Any(w => w.Contains("owner", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Read_FreeTextAuthor_StaysMetadataAndIsNotTheOwner(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", "---\ntitle: A\nauthor: Jane Doe\n---\nBody\n");

        var loaded = await fixture.Store.GetAsync(P("docs/a.md"), cancellationToken);

        _ = await Assert.That(loaded!.OwnerId).IsNull();
        _ = await Assert.That(loaded.Metadata["author"]).IsEqualTo("Jane Doe");
    }

    [Test]
    [Arguments("owner: a b")]
    [Arguments("owner: 12345")]
    [Arguments("owner: [x]")]
    [Arguments("owner: \"a\\tb\"")]
    [Arguments("TOOLONG")]
    public async Task Read_InvalidOwner_ReadsAsNoOwnerAndLogsWarning(string line)
    {
        line = line == "TOOLONG" ? "owner: " + new string('x', 257) : line;
        using var fixture = new FlatFileFixture();
        fixture.Write("docs/a.md", $"---\ntitle: A\n{line}\n---\nBody\n");

        var loaded = await fixture.Store.GetAsync(P("docs/a.md"), default);

        _ = await Assert.That(loaded!.OwnerId).IsNull();
        _ = await Assert
            .That(
                fixture.Warnings.Any(w =>
                    w.Contains("owner", StringComparison.Ordinal) && w.Contains("docs/a.md", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }
}
