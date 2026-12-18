namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Assets;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class FlatFileAssetStoreLanguageTests
{
    private const string Config = """
        site:
          title: Languages
          baseUrl: https://example.org
          language: en
          languages: [en, de]
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
        """;

    private static string Doc(string title) => $"---\ntitle: {title}\n---\nx";

    private static FlatFileFixture Site(string config = Config)
    {
        var fixture = new FlatFileFixture(config);
        fixture.Write("pages/docs/guide/index.md", Doc("Guide"));
        fixture.Write("pages/docs/guide/pic.png", "shared");
        fixture.Write("de/pages/docs/guide/index.md", Doc("Anleitung"));
        fixture.Write("de/pages/docs/guide/only-de.png", "german");
        return fixture;
    }

    private static FlatFileAssetStore StoreOf(FlatFileFixture f) =>
        (FlatFileAssetStore)f.Services.GetRequiredService<IAssetStore>();

    private static async Task<string> ReadAsync(FlatFileAssetStore store, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handle = await store.GetAsync(new AssetPath(path), ct);
        using var stream = await handle!.OpenReadAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(ct);
    }

    [Test]
    public async Task PageLocalFileInALanguageFolder_IsKnownListedAndReadable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        var store = StoreOf(fixture);

        var listed = await store.ListAsync(new AssetQuery(100), ct);

        _ = await Assert.That(store.PageAssets).Contains("de/pages/docs/guide/only-de.png");
        _ = await Assert.That(store.PageAssets).Contains("pages/docs/guide/pic.png");
        _ = await Assert.That(listed.Items.Select(i => i.Path.Value)).Contains("de/pages/docs/guide/only-de.png");
        _ = await Assert.That(await ReadAsync(store, "de/pages/docs/guide/only-de.png", ct)).IsEqualTo("german");
    }

    [Test]
    public async Task LanguageFolderFile_WinsSilentlyOverTheSharedOneOfTheSameName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        fixture.Write("de/pages/docs/guide/pic.png", "german-pic");
        var store = StoreOf(fixture);

        _ = await Assert.That(store.PageAssets).Contains("de/pages/docs/guide/pic.png");
        _ = await Assert.That(store.PageAssets).Contains("pages/docs/guide/pic.png");
        _ = await Assert.That(fixture.Warnings.Any()).IsFalse();
    }

    [Test]
    public async Task SharedFile_IsNotServedForALanguageWithoutPageButStaysForTheDefault(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("pages/docs/guide/index.md", Doc("Guide"));
        fixture.Write("pages/docs/guide/pic.png", "shared");
        fixture.Write("de/pages/other/index.md", Doc("Anderes"));
        fixture.Write("de/pages/other/x.png", "german");
        fixture.Write("de/pages/lonely/y.png", "no page");
        var store = StoreOf(fixture);

        _ = await Assert.That(store.PageAssets).Contains("pages/docs/guide/pic.png");
        _ = await Assert.That(store.PageAssets).Contains("de/pages/other/x.png");
        _ = await Assert.That(store.PageAssets).DoesNotContain("de/pages/lonely/y.png");
    }

    [Test]
    public async Task UnconfiguredLanguageFolder_StaysANormalFolder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = Site();
        fixture.Write("fr/pages/docs/guide/index.md", Doc("Guide fr"));
        fixture.Write("fr/pages/docs/guide/only-fr.png", "french");
        var store = StoreOf(fixture);

        _ = await Assert.That(store.PageAssets).DoesNotContain("fr/pages/docs/guide/only-fr.png");
        _ = await Assert.That(store.PageAssets).Contains("de/pages/docs/guide/only-de.png");
    }

    [Test]
    public async Task SingleLanguageSite_IgnoresAFolderThatLooksLikeALanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(
            Config.Replace("languages: [en, de]", "languages: [en]", StringComparison.Ordinal)
        );
        fixture.Write("pages/docs/guide/index.md", Doc("Guide"));
        fixture.Write("pages/docs/guide/pic.png", "shared");
        fixture.Write("de/pages/docs/guide/index.md", Doc("Anleitung"));
        fixture.Write("de/pages/docs/guide/only-de.png", "german");
        var store = StoreOf(fixture);

        _ = await Assert.That(store.PageAssets.Count).IsEqualTo(1);
        _ = await Assert.That(store.PageAssets).Contains("pages/docs/guide/pic.png");
    }

    [Test]
    public async Task CollectionThatExistsOnlyInALanguageFolder_ListsItsFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("de/pages/docs/guide/index.md", Doc("Anleitung"));
        fixture.Write("de/pages/docs/guide/only-de.png", "german");
        var store = StoreOf(fixture);

        _ = await Assert.That(store.PageAssets).Contains("de/pages/docs/guide/only-de.png");
    }

    [Test]
    public async Task LanguageFolderLinkedOutsideTheRoot_IsNotFollowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture(Config);
        fixture.Write("pages/docs/guide/index.md", Doc("Guide"));
        var outside = Directory.CreateTempSubdirectory("forgecms-outside-").FullName;
        try
        {
            var guide = Directory.CreateDirectory(Path.Combine(outside, "pages", "docs", "guide")).FullName;
            await File.WriteAllTextAsync(Path.Combine(guide, "index.md"), Doc("Out"), ct);
            await File.WriteAllTextAsync(Path.Combine(guide, "secret.png"), "secret", ct);
            if (!FlatFileFixture.TryLink(Path.Combine(fixture.Root, "de"), outside, true))
            {
                return;
            }

            var store = StoreOf(fixture);

            _ = await Assert.That(store.PageAssets.Any(p => p.Contains("secret", StringComparison.Ordinal))).IsFalse();
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }
}
