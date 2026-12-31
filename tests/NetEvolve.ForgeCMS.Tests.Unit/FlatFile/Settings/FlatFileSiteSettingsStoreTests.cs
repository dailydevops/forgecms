namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Settings;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Settings;

public class FlatFileSiteSettingsStoreTests
{
    private const string Site = "# keep me\nsite:\n  title: T\n  baseUrl: https://example.org\n";

    private static (FlatFileSiteSettingsStore Store, string File, SiteConfigurationLoader Loader) Create(
        TempDirectory dir,
        string yaml
    )
    {
        var file = Path.Combine(dir.Path, "forgecms.yaml");
        File.WriteAllText(file, yaml);
        var guard = new PathGuard(dir.Path);
        var loader = new SiteConfigurationLoader(guard.Root, NullLogger<SiteConfigurationLoader>.Instance);
        loader.Load();
        return (new FlatFileSiteSettingsStore(guard, loader), file, loader);
    }

    [Test]
    public async Task Read_MissingSection_ReturnsNull(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);

        _ = await Assert.That(await store.ReadAsync("seo", cancellationToken)).IsNull();
    }

    [Test]
    public async Task Read_ExistingSection_ReturnsValues(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site + "seo:\n  robots: noindex\n  tags: [a, b]\n");

        var values = await store.ReadAsync("seo", cancellationToken);

        _ = await Assert.That(values!["robots"]).IsEqualTo("noindex");
        _ = await Assert.That(((IEnumerable<object?>)values["tags"]!).Count()).IsEqualTo(2);
    }

    [Test]
    public async Task Write_NewSection_AppendsAndKeepsCommentsAndOtherSections(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, loader) = Create(dir, Site);

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["robots"] = "noindex" }, cancellationToken);

        var text = await File.ReadAllTextAsync(file, cancellationToken);
        _ = await Assert.That(text).StartsWith(Site);
        _ = await Assert.That(text).Contains("seo:");
        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["robots"]).IsEqualTo("noindex");
        _ = await Assert.That(loader.Current.Sections.ContainsKey("seo")).IsTrue();
        _ = await Assert.That(Directory.GetFiles(dir.Path, ".*.tmp")).IsEmpty();
    }

    [Test]
    public async Task Write_ExistingSection_ReplacesOnlyThatSection(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(
            dir,
            Site + "# before\nseo:\n  robots: noindex\n  old: 1\n# after\nother:\n  x: y\n"
        );

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["robots"] = "all" }, cancellationToken);

        var text = await File.ReadAllTextAsync(file, cancellationToken);
        _ = await Assert.That(text).Contains("# keep me").And.Contains("# before").And.Contains("# after");
        _ = await Assert.That(text).Contains("other:\n  x: y");
        _ = await Assert.That(text).DoesNotContain("old");
        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["robots"]).IsEqualTo("all");
    }

    [Test]
    [Arguments("site")]
    [Arguments("collections")]
    [Arguments("publishing")]
    [Arguments("consent")]
    [Arguments("../x")]
    [Arguments("a b")]
    [Arguments("")]
    public async Task Write_InvalidOrCoreSection_Throws(string section, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);

        _ = await Assert
            .That(async () => await store.WriteAsync(section, new Dictionary<string, object?>(), cancellationToken))
            .Throws<ArgumentException>();
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(Site);
    }

    [Test]
    public async Task Write_UnserializableValue_FailsWithoutPathAndLeavesFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);

        var ex = await Assert
            .That(async () =>
                await store.WriteAsync(
                    "seo",
                    new Dictionary<string, object?> { ["k"] = new object() },
                    cancellationToken
                )
            )
            .Throws<ArgumentException>();

        _ = await Assert.That(ex!.Message).DoesNotContain(dir.Path);
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(Site);
    }

    [Test]
    public async Task Write_MissingFile_FailsWithoutPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        File.Delete(file);

        var ex = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cancellationToken))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(ex!.Message).DoesNotContain(dir.Path);
    }

    [Test]
    public async Task Write_Concurrent_KeepsAllSections(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);

        await Task.WhenAll(
            Enumerable
                .Range(0, 10)
                .Select(i =>
                    store
                        .WriteAsync($"s{i}", new Dictionary<string, object?> { ["v"] = "x" }, cancellationToken)
                        .AsTask()
                )
        );

        for (var i = 0; i < 10; i++)
        {
            _ = await Assert.That(await store.ReadAsync($"s{i}", cancellationToken)).IsNotNull();
        }
    }
}
