namespace NetEvolve.ForgeCMS.Tests.Contracts.Assets;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using TUnit.Assertions.Enums;

/// <summary>
/// Contract every <see cref="IAssetStore"/> implementation must pass. To run it against an implementation,
/// derive a concrete test class and override <see cref="CreateStore"/>; TUnit runs the inherited tests.
/// Each test gets a fresh, empty store.
/// </summary>
public abstract class AssetStoreContractTests
{
    private const string Png = "image/png";
    private const string Text = "text/plain";

    /// <summary>
    /// Gets the path prefix the suite puts in front of every asset path it builds, including list filters and
    /// expected paths. The default is empty; a store that writes only below a folder overrides it, for example
    /// with <c>media/</c>.
    /// </summary>
    protected virtual string PathPrefix => string.Empty;

    /// <summary>
    /// Gets the media type used by the binary round-trip case. The default is <c>application/octet-stream</c>;
    /// a store with an allow-list of media types overrides it with an accepted type.
    /// </summary>
    protected virtual string BinaryMediaType => "application/octet-stream";

    /// <summary>Creates a fresh, empty store for one test.</summary>
    /// <returns>The store under test.</returns>
    protected abstract IAssetStore CreateStore();

    [Test]
    public async Task Get_Missing_ReturnsNull()
    {
        var store = CreateStore();

        _ = await Assert.That(await store.GetAsync(PathOf("img/none.png"), default)).IsNull();
    }

    [Test]
    public async Task Get_Existing_ReturnsSavedMetadata()
    {
        var store = CreateStore();
        var saved = await SaveAsync(store, "img/a.png", "abc", Png);

        var loaded = await store.GetAsync(saved.Path, default);

        _ = await Assert.That(loaded).IsNotNull();
        _ = await Assert.That(loaded!.Info.Id).IsEqualTo(saved.Id);
        _ = await Assert.That(loaded.Info.Path).IsEqualTo(PathOf("img/a.png"));
        _ = await Assert.That(loaded.Info.ContentType).IsEqualTo(Png);
        _ = await Assert.That(loaded.Info.Length).IsEqualTo(3L);
        _ = await Assert.That(loaded.Info.Version).IsEqualTo(saved.Version);
    }

    [Test]
    public async Task Save_New_ReturnsMetadataOfStoredContent()
    {
        var store = CreateStore();

        var saved = await SaveAsync(store, "img/a.png", "héllo", Png);

        _ = await Assert.That(saved.Path).IsEqualTo(PathOf("img/a.png"));
        _ = await Assert.That(saved.ContentType).IsEqualTo(Png);
        _ = await Assert.That(saved.Length).IsEqualTo((long)Encoding.UTF8.GetByteCount("héllo"));
    }

    [Test]
    public async Task OpenRead_ReturnsSavedContent()
    {
        var store = CreateStore();
        var saved = await SaveAsync(store, "docs/a.txt", "hello world", Text);

        _ = await Assert.That(await ReadAsync(store, saved.Path)).IsEqualTo("hello world");
    }

    [Test]
    public async Task OpenRead_CalledTwice_ReturnsIndependentStreams()
    {
        var store = CreateStore();
        var saved = await SaveAsync(store, "docs/a.txt", "hello", Text);
        var handle = await store.GetAsync(saved.Path, default);

        await using var first = await handle!.OpenReadAsync(default);
        await using var second = await handle.OpenReadAsync(default);

        _ = await Assert.That(first).IsNotSameReferenceAs(second);
        _ = await Assert.That(await ReadAllAsync(first, default)).IsEqualTo("hello");
        _ = await Assert.That(await ReadAllAsync(second, default)).IsEqualTo("hello");
    }

    [Test]
    public async Task Save_BinaryContent_RoundTripsBytes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = CreateStore();
        byte[] bytes = [0, 1, 2, 254, 255, 0, 128];
        var path = PathOf("bin/a.dat");

        var saved = await store.SaveAsync(path, new MemoryStream(bytes), BinaryMediaType, null, default);
        var handle = await store.GetAsync(path, default);
        await using var stream = await handle!.OpenReadAsync(default);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, ct);

        _ = await Assert.That(saved.Length).IsEqualTo(bytes.LongLength);
        _ = await Assert.That(copy.ToArray()).IsEquivalentTo(bytes);
    }

    [Test]
    public async Task Save_EmptyContent_StoresZeroLengthAsset()
    {
        var store = CreateStore();

        var saved = await SaveAsync(store, "docs/empty.txt", string.Empty, Text);

        _ = await Assert.That(saved.Length).IsEqualTo(0L);
        _ = await Assert.That(await ReadAsync(store, saved.Path)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Save_WithCurrentVersion_OverwritesContentAndChangesVersion()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);

        var second = await SaveAsync(store, "docs/a.txt", "three", Text, first.Version);

        _ = await Assert.That(second.Version).IsNotEqualTo(first.Version);
        _ = await Assert.That(second.Length).IsEqualTo(5L);
        _ = await Assert.That(await ReadAsync(store, second.Path)).IsEqualTo("three");
        var loaded = await store.GetAsync(second.Path, default);
        _ = await Assert.That(loaded!.Info.Version).IsEqualTo(second.Version);
    }

    [Test]
    public async Task Save_StaleVersion_ThrowsConflictAndKeepsStoredAsset()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);
        _ = await SaveAsync(store, "docs/a.txt", "two", Text, first.Version);

        _ = await Assert
            .That(async () => await SaveAsync(store, "docs/a.txt", "stale", Text, first.Version))
            .Throws<AssetConflictException>();
        _ = await Assert.That(await ReadAsync(store, first.Path)).IsEqualTo("two");
    }

    [Test]
    public async Task Save_MissingAssetWithExpectedVersion_ThrowsNotFound()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await SaveAsync(store, "docs/none.txt", "x", Text, new AssetVersion("v1")))
            .Throws<AssetNotFoundException>();
        _ = await Assert.That(await store.GetAsync(PathOf("docs/none.txt"), default)).IsNull();
    }

    [Test]
    public async Task Delete_CurrentVersion_RemovesAsset()
    {
        var store = CreateStore();
        var saved = await SaveAsync(store, "docs/a.txt", "one", Text);

        await store.DeleteAsync(saved.Path, saved.Version, default);

        _ = await Assert.That(await store.GetAsync(saved.Path, default)).IsNull();
    }

    [Test]
    public async Task Delete_StaleVersion_ThrowsConflictAndKeepsAsset()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);
        _ = await SaveAsync(store, "docs/a.txt", "two", Text, first.Version);

        _ = await Assert
            .That(async () => await store.DeleteAsync(first.Path, first.Version, default))
            .Throws<AssetConflictException>();
        _ = await Assert.That(await ReadAsync(store, first.Path)).IsEqualTo("two");
    }

    [Test]
    public async Task Delete_Missing_ThrowsNotFound()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.DeleteAsync(PathOf("docs/none.txt"), new AssetVersion("v1"), default))
            .Throws<AssetNotFoundException>();
    }

    [Test]
    public async Task Delete_ThenSaveNew_Succeeds()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);
        await store.DeleteAsync(first.Path, first.Version, default);

        var again = await SaveAsync(store, "docs/a.txt", "two", Text);

        _ = await Assert.That(await ReadAsync(store, again.Path)).IsEqualTo("two");
    }

    [Test]
    public async Task List_Empty_ReturnsEmptyPage()
    {
        var store = CreateStore();

        var result = await store.ListAsync(new AssetQuery(10), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task List_WithoutFilter_ReturnsAllAssets()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10), default);

        _ = await Assert.That(result.TotalCount).IsEqualTo(4);
        _ = await Assert
            .That(Paths(result))
            .IsEquivalentTo(Expected("docs/a.txt", "docs/b.txt", "img/a.png", "img/b.png"));
    }

    [Test]
    public async Task List_ByPathPrefix_ReturnsOnlyMatches()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10, PathPrefix: PathPrefix + "img/"), default);

        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
        _ = await Assert.That(Paths(result)).IsEquivalentTo(Expected("img/a.png", "img/b.png"));
    }

    [Test]
    public async Task List_PathPrefix_IsOrdinalAndCaseSensitive()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10, PathPrefix: PathPrefix + "IMG/"), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task List_ByContentType_ReturnsOnlyMatches()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10, ContentType: Text), default);

        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
        _ = await Assert.That(Paths(result)).IsEquivalentTo(Expected("docs/a.txt", "docs/b.txt"));
    }

    [Test]
    public async Task List_PrefixAndContentType_AreCombined()
    {
        var store = CreateStore();
        await SeedAsync(store);
        _ = await SaveAsync(store, "img/c.txt", "c", Text);

        var result = await store.ListAsync(
            new AssetQuery(10, PathPrefix: PathPrefix + "img/", ContentType: Text),
            default
        );

        _ = await Assert.That(Paths(result)).IsEquivalentTo(Expected("img/c.txt"));
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task List_Paging_ReturnsPageSizeItemsAndTotalCount()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var first = await store.ListAsync(new AssetQuery(3), default);
        var second = await store.ListAsync(new AssetQuery(3, Page: 2), default);

        _ = await Assert.That(first.Items.Count).IsEqualTo(3);
        _ = await Assert.That(first.TotalCount).IsEqualTo(4);
        _ = await Assert.That(first.Page).IsEqualTo(1);
        _ = await Assert.That(first.PageSize).IsEqualTo(3);
        _ = await Assert.That(second.Items.Count).IsEqualTo(1);
        _ = await Assert.That(second.TotalCount).IsEqualTo(4);
        _ = await Assert.That(second.Page).IsEqualTo(2);
    }

    [Test]
    public async Task List_ReflectsSaveAndDelete()
    {
        var store = CreateStore();
        var a = await SaveAsync(store, "docs/a.txt", "a", Text);
        _ = await SaveAsync(store, "docs/b.txt", "b", Text);
        await store.DeleteAsync(a.Path, a.Version, default);

        var result = await store.ListAsync(new AssetQuery(10), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(Expected("docs/b.txt"));
    }

    [Test]
    public async Task List_ReturnsAssetsOrderedByPathOrdinalAscending()
    {
        var store = CreateStore();
        _ = await SaveAsync(store, "b.txt", "1", Text);
        _ = await SaveAsync(store, "a/z.txt", "2", Text);
        _ = await SaveAsync(store, "B.txt", "3", Text);
        _ = await SaveAsync(store, "a.txt", "4", Text);

        var result = await store.ListAsync(new AssetQuery(10), default);

        _ = await Assert
            .That(result.Items.Select(i => i.Path.Value).ToArray())
            .IsEquivalentTo(Expected("B.txt", "a.txt", "a/z.txt", "b.txt"), CollectionOrdering.Matching);
    }

    [Test]
    public async Task List_PageBeyondLast_ReturnsEmptyItemsWithRealTotalCount()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(3, Page: 5), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(4);
        _ = await Assert.That(result.Page).IsEqualTo(5);
        _ = await Assert.That(result.PageSize).IsEqualTo(3);
    }

    [Test]
    public async Task List_ContentType_IgnoresCase()
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10, ContentType: "IMAGE/PNG"), default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(Expected("img/a.png", "img/b.png"));
    }

    [Test]
    [Arguments("image")]
    [Arguments("image/")]
    [Arguments("image/*")]
    [Arguments("image/pn")]
    public async Task List_ContentType_IsNoPrefixMatchAndNoWildcard(string filter)
    {
        var store = CreateStore();
        await SeedAsync(store);

        var result = await store.ListAsync(new AssetQuery(10, ContentType: filter), default);

        _ = await Assert.That(result.Items).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Save_NullExpectedVersionOnExistingPath_ThrowsConflictAndKeepsStoredAsset()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);

        _ = await Assert
            .That(async () => await SaveAsync(store, "docs/a.txt", "other", Text))
            .Throws<AssetConflictException>();
        _ = await Assert.That(await ReadAsync(store, first.Path)).IsEqualTo("one");
    }

    [Test]
    public async Task Save_Overwrite_KeepsAssetId()
    {
        var store = CreateStore();
        var first = await SaveAsync(store, "docs/a.txt", "one", Text);

        var second = await SaveAsync(store, "docs/a.txt", "two", Text, first.Version);

        _ = await Assert.That(second.Id).IsEqualTo(first.Id);
        _ = await Assert.That(second.Version).IsNotEqualTo(first.Version);
    }

    [Test]
    public async Task Save_ReadsFromCurrentPosition_DoesNotRewindOrDisposeStream(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = CreateStore();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("skipped-kept"));
        stream.Position = "skipped-".Length;

        var saved = await store.SaveAsync(PathOf("docs/a.txt"), stream, Text, null, default);

        _ = await Assert.That(saved.Length).IsEqualTo((long)"kept".Length);
        _ = await Assert.That(await ReadAsync(store, saved.Path)).IsEqualTo("kept");
        _ = await Assert.That(stream.Position).IsEqualTo(stream.Length);
        _ = await Assert.That(stream.CanRead).IsTrue();
    }

    [Test]
    public async Task Get_UninitializedPath_ThrowsArgumentException()
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.GetAsync(default, default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Delete_UninitializedPath_ThrowsArgumentException()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.DeleteAsync(default, new AssetVersion("v1"), default))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Save_UninitializedPath_ThrowsArgumentException()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.SaveAsync(default, new MemoryStream(), Text, null, default))
            .Throws<ArgumentException>();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    public async Task Save_NullEmptyOrWhitespaceContentType_ThrowsArgumentException(string? contentType)
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await SaveAsync(store, "docs/a.txt", "x", contentType!))
            .Throws<ArgumentException>();
        _ = await Assert.That(await store.GetAsync(PathOf("docs/a.txt"), default)).IsNull();
    }

    [Test]
    [Arguments("../secret.txt")]
    [Arguments("docs/../../secret.txt")]
    [Arguments("docs/./a.txt")]
    [Arguments("/docs/a.txt")]
    [Arguments("docs\\a.txt")]
    [Arguments("docs//a.txt")]
    [Arguments("")]
    public async Task Path_TraversalOrMalformed_IsRejected(string value)
    {
        _ = await Assert.That(AssetPath.TryCreate(value, out _)).IsFalse();
        _ = await Assert.That(() => new AssetPath(value)).Throws<InvalidAssetPathException>();
    }

    [Test]
    public async Task Path_DifferingOnlyInCase_AreDistinctAssets()
    {
        var store = CreateStore();
        _ = await SaveAsync(store, "docs/a.txt", "lower", Text);
        _ = await SaveAsync(store, "docs/A.txt", "upper", Text);

        _ = await Assert.That(await ReadAsync(store, PathOf("docs/a.txt"))).IsEqualTo("lower");
        _ = await Assert.That(await ReadAsync(store, PathOf("docs/A.txt"))).IsEqualTo("upper");
    }

    private AssetPath PathOf(string path) => new(PathPrefix + path);

    private string[] Expected(params string[] paths) => [.. paths.Select(p => PathPrefix + p)];

    private ValueTask<AssetInfo> SaveAsync(
        IAssetStore store,
        string path,
        string content,
        string contentType,
        AssetVersion? expected = null
    ) =>
        store.SaveAsync(
            PathOf(path),
            new MemoryStream(Encoding.UTF8.GetBytes(content)),
            contentType,
            expected,
            default
        );

    private static async Task<string> ReadAsync(IAssetStore store, AssetPath path)
    {
        var handle = await store.GetAsync(path, default);
        await using var stream = await handle!.OpenReadAsync(default);
        return await ReadAllAsync(stream, default);
    }

    private static async Task<string> ReadAllAsync(Stream stream, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        return await reader.ReadToEndAsync(ct);
    }

    private static string[] Paths(PagedResult<AssetInfo> result) => [.. result.Items.Select(i => i.Path.Value).Order()];

    private async Task SeedAsync(IAssetStore store)
    {
        _ = await SaveAsync(store, "docs/a.txt", "a", Text);
        _ = await SaveAsync(store, "docs/b.txt", "b", Text);
        _ = await SaveAsync(store, "img/a.png", "c", Png);
        _ = await SaveAsync(store, "img/b.png", "d", Png);
    }
}
