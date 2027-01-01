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

    [Test]
    public async Task Constructor_NullGuard_Throws() =>
        _ = await Assert.That(() => new FlatFileSiteSettingsStore(null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task Dispose_ThenWrite_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);
        store.Dispose();

        _ = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cancellationToken))
            .Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task Read_MissingFile_FailsWithoutPath(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        File.Delete(file);

        var ex = await Assert
            .That(async () => await store.ReadAsync("seo", cancellationToken))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(ex!.Message).DoesNotContain(dir.Path);
    }

    [Test]
    public async Task Read_NullSection_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);

        _ = await Assert
            .That(async () => await store.ReadAsync(null!, cancellationToken))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Write_NullArguments_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);

        _ = await Assert
            .That(async () => await store.WriteAsync(null!, new Dictionary<string, object?>(), cancellationToken))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That(async () => await store.WriteAsync("seo", null!, cancellationToken))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Cancelled_ReadAndWrite_Throw(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.That(async () => await store.ReadAsync("seo", cts.Token)).Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(Site);
    }

    [Test]
    [Arguments("site: [unclosed\n")]
    [Arguments("a: b: c\n")]
    public async Task ReadAndWrite_MalformedYaml_Throw(string yaml, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        await File.WriteAllTextAsync(file, yaml, cancellationToken);

        _ = await Assert
            .That(async () => await store.ReadAsync("seo", cancellationToken))
            .Throws<InvalidOperationException>();
        _ = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cancellationToken))
            .Throws<InvalidOperationException>();
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(yaml);
    }

    [Test]
    [Arguments("")]
    [Arguments("- a\n- b\n")]
    [Arguments("{site: {title: T}}\n")]
    public async Task ReadAndWrite_RootNotBlockMapping_Throw(string yaml, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        await File.WriteAllTextAsync(file, yaml, cancellationToken);

        _ = await Assert
            .That(async () => await store.ReadAsync("seo", cancellationToken))
            .Throws<InvalidOperationException>();
        _ = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cancellationToken))
            .Throws<InvalidOperationException>();
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(yaml);
    }

    [Test]
    public async Task Read_ScalarSection_ReturnsEmptyDictionary(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site + "seo: plain\n");

        var values = await store.ReadAsync("seo", cancellationToken);

        _ = await Assert.That(values).IsNotNull();
        _ = await Assert.That(values!.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Read_NestedValues_ReturnsMapsListsAndNulls(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site + "seo:\n  nested:\n    a: b\n  list:\n    - x\n    - y\n  empty:\n");

        var values = await store.ReadAsync("seo", cancellationToken);

        var nested = (IReadOnlyDictionary<string, object?>)values!["nested"]!;
        _ = await Assert.That(nested["a"]).IsEqualTo("b");
        _ = await Assert
            .That(((IEnumerable<object?>)values["list"]!).Cast<string>().ToArray())
            .IsEquivalentTo(["x", "y"]);
        _ = await Assert.That(values.ContainsKey("empty")).IsTrue();
    }

    [Test]
    public async Task Write_NormalizedValues_RoundTripInvariant(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, _, _) = Create(dir, Site);
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            await store.WriteAsync(
                "seo",
                new Dictionary<string, object?>
                {
                    ["n"] = null,
                    ["i"] = 5,
                    ["d"] = 1.5,
                    ["m"] = 2.5m,
                    ["b"] = true,
                    ["list"] = new object?[] { "x", 3 },
                    ["map"] = new Dictionary<string, object?> { ["k"] = 7L },
                },
                cancellationToken
            );
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }

        var values = (await store.ReadAsync("seo", cancellationToken))!;
        _ = await Assert.That(values["i"]).IsEqualTo("5");
        _ = await Assert.That(values["d"]).IsEqualTo("1.5");
        _ = await Assert.That(values["m"]).IsEqualTo("2.5");
        _ = await Assert.That(values["b"]).IsEqualTo("true");
        _ = await Assert.That(((IReadOnlyDictionary<string, object?>)values["map"]!)["k"]).IsEqualTo("7");
        _ = await Assert
            .That(((IEnumerable<object?>)values["list"]!).Cast<string>().ToArray())
            .IsEquivalentTo(["x", "3"]);
    }

    [Test]
    public async Task Write_LastSectionWithTrailingComment_KeepsComment(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site + "seo:\n  a: 1\n\n# trailing\n");

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["a"] = "2" }, cancellationToken);

        var text = await File.ReadAllTextAsync(file, cancellationToken);
        _ = await Assert.That(text).Contains("# keep me");
        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["a"]).IsEqualTo("2");
    }

    [Test]
    public async Task Write_WithoutLoader_StillWritesFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (_, file, _) = Create(dir, Site);
        using var store = new FlatFileSiteSettingsStore(new PathGuard(dir.Path));

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["a"] = "1" }, cancellationToken);

        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).Contains("seo:");
    }

    [Test]
    public async Task Write_ReadOnlyDirectory_FailsWithoutPathAndKeepsFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var mode = File.GetUnixFileMode(dir.Path);
        File.SetUnixFileMode(dir.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var ex = await Assert
                .That(async () =>
                    await store.WriteAsync("seo", new Dictionary<string, object?> { ["a"] = "1" }, cancellationToken)
                )
                .Throws<InvalidOperationException>();
            _ = await Assert.That(ex!.Message).DoesNotContain(dir.Path);
        }
        finally
        {
            File.SetUnixFileMode(dir.Path, mode);
        }

        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(Site);
    }

    [Test]
    [Arguments(2)]
    [Arguments(4)]
    public async Task Write_IndentedRoot_ReplacesSectionInPlace(int width, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var pad = new string(' ', width);
        var (store, file, _) = Create(
            dir,
            $"{pad}site:\n{pad}  title: T\n{pad}  baseUrl: https://example.org\n{pad}seo:\n{pad}  robots: noindex\n{pad}    # inner\n{pad}# after\n{pad}other:\n{pad}  x: y\n"
        );

        await store.WriteAsync(
            "seo",
            new Dictionary<string, object?>
            {
                ["robots"] = "all",
                ["text"] = "a\n\n  b",
                ["map"] = new Dictionary<string, object?> { ["list"] = new object?[] { "p", "q" } },
            },
            cancellationToken
        );

        var values = (await store.ReadAsync("seo", cancellationToken))!;
        _ = await Assert.That(values["robots"]).IsEqualTo("all");
        _ = await Assert.That(values["text"]).IsEqualTo("a\n\n  b");
        _ = await Assert.That(values.ContainsKey("map")).IsTrue();
        _ = await Assert.That(await store.ReadAsync("robots", cancellationToken)).IsNull();
        _ = await Assert.That((await store.ReadAsync("other", cancellationToken))!["x"]).IsEqualTo("y");
        var text = await File.ReadAllTextAsync(file, cancellationToken);
        _ = await Assert.That(text).Contains($"\n{pad}# after\n{pad}other:");
        _ = await Assert.That(text).DoesNotContain("# inner");
    }

    [Test]
    public async Task Write_IndentedRoot_AppendsAtRootIndent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, "  site:\n    title: T\n    baseUrl: https://example.org\n");

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["robots"] = "all" }, cancellationToken);

        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["robots"]).IsEqualTo("all");
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).Contains("\n  seo:\n    robots:");
    }

    [Test]
    public async Task Write_SectionLandsOutsideFirstDocument_ThrowsAndKeepsFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        const string yaml = "site:\n  title: T\n---\nother: x\n";
        var (store, file, _) = Create(dir, Site);
        await File.WriteAllTextAsync(file, yaml, cancellationToken);

        _ = await Assert
            .That(async () => await store.WriteAsync("seo", new Dictionary<string, object?>(), cancellationToken))
            .Throws<InvalidOperationException>();
        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo(yaml);
    }

    [Test]
    [Arguments("---\nother: x\n")]
    [Arguments("# next\n---\nother: x\n---\nthird: y\n")]
    [Arguments("...\n---\nother: x\n")]
    [Arguments("--- # second\n- a\n")]
    public async Task Write_LastSectionOfFirstDocument_KeepsLaterDocuments(
        string later,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var (store, file, _) = Create(dir, Site + "seo:\n  robots: noindex\n" + later);

        await store.WriteAsync("seo", new Dictionary<string, object?> { ["robots"] = "all" }, cancellationToken);

        var text = await File.ReadAllTextAsync(file, cancellationToken);
        _ = await Assert.That(text).EndsWith("\n" + later);
        _ = await Assert.That((await store.ReadAsync("seo", cancellationToken))!["robots"]).IsEqualTo("all");
    }
}
