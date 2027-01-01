namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Migration;

/// <summary>Import and migration report what the run really does.</summary>
public sealed class ImportReportChecksTests
{
    private static readonly string[] Rejected = ["docs/bad.md", "news/a.md", "docs/wrong.md", "de/docs/single.md"];
    private static readonly string[] Bad = ["docs/bad.md"];
    private static readonly string[] Media = ["media/a.txt", "media/b.txt"];
    private static readonly string[] Both = ["a", "b"];

    private sealed class Priced
    {
        public int Price { get; set; }
    }

    private sealed class Site(params string[] languages) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Synthetic",
                new Uri("https://example.org"),
                [new CollectionDefinition("docs", "docs", new UrlPattern("/docs/{path}"), null, "PageLayout")],
                null,
                "en",
                [.. languages.Select(l => new SiteLanguage(l))],
                MissingTranslationMode.Fallback
            );
    }

    private static ContentItem Item(string path, object? price = null, string collection = "docs") =>
        FakeImporter.Item(path) with
        {
            Collection = collection,
            Metadata = price is null
                ? new Dictionary<string, object?>()
                : new Dictionary<string, object?> { ["price"] = price },
        };

    private static ServiceProvider Build(IContentStore store, FakeImporter importer, params string[] languages)
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms().AddContentType<Priced>("docs");
        _ = services
            .AddSingleton(store)
            .AddSingleton<IContentImporter>(importer)
            .AddSingleton<ISiteConfigurationProvider>(new Site(languages));
        return services.BuildServiceProvider();
    }

    private static async Task<ImportReport> ImportAsync(
        IContentStore store,
        FakeImporter importer,
        bool dryRun,
        CancellationToken ct,
        params string[] languages
    )
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(store, importer, languages);
        return await sp.GetRequiredService<IImportService>()
            .RunAsync("fake", new MemoryStream([1]), "site.zip", null, dryRun, null, ct);
    }

    private static ImportItemStatus StatusOf(ImportReport report, string path) =>
        report.Items.Single(i => i.Path == path).Status;

    [Test]
    public async Task Rerun_EqualListsOfDifferentTypes_AreIdentical_ChangedListsDiffer(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        static ContentItem Tagged(string path, object tags) =>
            Item(path) with
            {
                Metadata = new Dictionary<string, object?> { ["tags"] = tags },
            };
        _ = await store.SaveAsync(Tagged("docs/same.md", new List<object?> { "a", "b" }), null, ct);
        _ = await store.SaveAsync(Tagged("docs/changed.md", new List<object?> { "a" }), null, ct);
        var importer = new FakeImporter();
        importer.Items.AddRange([Tagged("docs/same.md", Both), Tagged("docs/changed.md", new List<object?> { "b" })]);

        var report = await ImportAsync(store, importer, dryRun: false, ct);

        _ = await Assert.That(report.Problems.Any(p => p.Path == "docs/same.md")).IsFalse();
        _ = await Assert.That(report.Problems.Any(p => p.Path == "docs/changed.md")).IsTrue();
    }

    [Test]
    public async Task InvalidItemsAndUnknownCollections_FailAlikeInDryAndRealRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        importer.Items.AddRange([
            Item("docs/bad.md", "not a number"),
            Item("news/a.md", collection: "news"),
            Item("docs/wrong.md", collection: "news"),
            Item("de/docs/single.md"),
            Item("docs/good.md", 5),
        ]);
        var store = new InMemoryContentStore();

        var dry = await ImportAsync(new InMemoryContentStore(), importer, dryRun: true, ct);
        var real = await ImportAsync(store, importer, dryRun: false, ct);

        _ = await Assert.That(real.Items.ToArray()).IsEquivalentTo(dry.Items.ToArray());
        _ = await Assert.That(real.Problems.ToArray()).IsEquivalentTo(dry.Problems.ToArray());
        foreach (var path in Rejected)
        {
            _ = await Assert.That(StatusOf(real, path)).IsEqualTo(ImportItemStatus.Failed);
            _ = await Assert.That(await store.GetAsync(new ContentPath(path), ct)).IsNull();
        }

        _ = await Assert.That(real.Problems.Single(p => p.Path == "docs/bad.md").Message).Contains("Price");
        _ = await Assert.That(StatusOf(real, "docs/good.md")).IsEqualTo(ImportItemStatus.Created);
    }

    [Test]
    public async Task LanguageFolder_OfAMultilingualSite_IsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        importer.Items.Add(Item("de/docs/a.md"));

        var report = await ImportAsync(new InMemoryContentStore(), importer, true, ct, "en", "de");

        _ = await Assert.That(StatusOf(report, "de/docs/a.md")).IsEqualTo(ImportItemStatus.Created);
    }

    [Test]
    public async Task Migration_InvalidItem_IsReportedAlikeInDryAndRealRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryContentStore();
        _ = await source.SaveAsync(Item("docs/bad.md", "not a number"), null, ct);
        _ = await source.SaveAsync(Item("docs/good.md", 5), null, ct);
        var target = new InMemoryContentStore();
        var services = new ServiceCollection();
        _ = services
            .AddForgeCms()
            .AddContentType<Priced>("docs")
            .AddMigrationStore("a", _ => source)
            .AddMigrationStore("b", _ => target);
        _ = services.AddSingleton<ISiteConfigurationProvider>(new Site());
        using var sp = services.BuildServiceProvider();
        var migration = sp.GetRequiredService<IMigrationService>();

        var dry = await migration.MigrateContentAsync("a", "b", options: new() { DryRun = true }, ct: ct);
        var real = await migration.MigrateContentAsync("a", "b", options: new() { DryRun = false }, ct: ct);

        foreach (var report in new[] { dry, real })
        {
            _ = await Assert.That(report.Copied).IsEqualTo(1);
            _ = await Assert.That(report.Mismatches.ToArray()).IsEquivalentTo(Bad);
        }

        _ = await Assert.That(await target.GetAsync(new ContentPath("docs/bad.md"), ct)).IsNull();
    }

    [Test]
    public async Task ContentMigration_FailingSave_IsListed_AndTheRunContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryContentStore();
        _ = await source.SaveAsync(Item("docs/a.md"), null, ct);
        _ = await source.SaveAsync(Item("docs/b.md"), null, ct);
        var target = new CountingContentStore(new InMemoryContentStore(), throwOnWrite: true);

        var report = await ContentMigrator.CopyAsync(source, target, ["docs"], dryRun: false, ct);

        _ = await Assert.That(target.Writes).IsEqualTo(2);
        _ = await Assert.That(report.Copied).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches.ToArray()).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
    }

    [Test]
    public async Task AssetMigration_FailingSave_IsListed_AndTheRunContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryAssetStore();
        foreach (var name in Media)
        {
            _ = await source.SaveAsync(new AssetPath(name), new MemoryStream([1]), "text/plain", null, ct);
        }

        var target = new CountingAssetStore(new InMemoryAssetStore(), throwOnWrite: true);

        var report = await AssetMigrator.CopyAsync(source, target, dryRun: false, ct);

        _ = await Assert.That(target.Writes).IsEqualTo(2);
        _ = await Assert.That(report.Copied).IsEqualTo(0);
        _ = await Assert.That(report.Mismatches.ToArray()).IsEquivalentTo(["media/a.txt", "media/b.txt"]);
    }
}
