namespace NetEvolve.ForgeCMS.Tests.Unit.Migration;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

public sealed class MigrationServiceTests
{
    private sealed class FixedSite(params string[] collections) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Synthetic",
                new Uri("https://example.org"),
                [
                    .. collections.Select(c => new CollectionDefinition(
                        c,
                        c,
                        new UrlPattern("/" + c + "/{path}"),
                        null,
                        "PageLayout"
                    )),
                ]
            );
    }

    private static ContentItem Item(string collection, string path) =>
        new()
        {
            Id = ContentId.New(),
            Collection = collection,
            Path = new ContentPath(path),
            Title = "T " + path,
            Body = "Body " + path,
        };

    private static async Task<InMemoryContentStore> SeedAsync(CancellationToken ct, params string[] paths)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        foreach (var path in paths)
        {
            _ = await store.SaveAsync(Item(path.Split('/')[0], path), null, ct);
        }

        return store;
    }

    private static ServiceProvider Build(Action<IForgeCmsBuilder> configure, ISiteConfigurationProvider? site = null)
    {
        var services = new ServiceCollection();
        var builder = services.AddForgeCms();
        if (site is not null)
        {
            _ = services.AddSingleton(site);
        }

        configure(builder);
        return services.BuildServiceProvider();
    }

    private static IMigrationService Service(ServiceProvider sp) => sp.GetRequiredService<IMigrationService>();

    [Test]
    public async Task GetStores_WithoutRegistrations_IsEmpty()
    {
        using var sp = Build(_ => { });

        _ = await Assert.That(Service(sp).GetStores().Count).IsEqualTo(0);
    }

    [Test]
    public async Task GetStores_ListsDescriptorsInRegistrationOrder()
    {
        using var sp = Build(b =>
            b.AddMigrationStore("a", _ => new InMemoryContentStore(), "First")
                .AddMigrationAssetStore("a", _ => new InMemoryAssetStore())
                .AddMigrationStore("b", _ => new InMemoryContentStore())
        );

        var stores = Service(sp).GetStores();

        _ = await Assert
            .That(stores.Select(s => (s.Name, s.Kind)))
            .IsEquivalentTo([
                ("a", MigrationStoreKind.Content),
                ("a", MigrationStoreKind.Assets),
                ("b", MigrationStoreKind.Content),
            ]);
        _ = await Assert.That(stores[0].Description).IsEqualTo("First");
    }

    [Test]
    public async Task Start_DuplicateNameOfOneKind_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(b =>
            b.AddMigrationStore("dup", _ => new InMemoryContentStore())
                .AddMigrationStore("dup", _ => new InMemoryContentStore())
        );

        _ = await Assert
            .That(() => sp.GetRequiredService<IOptions<MigrationRegistryOptions>>().Value)
            .Throws<OptionsValidationException>();
        _ = await Assert.That(() => Service(sp)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Start_SameNameForDifferentKinds_IsAllowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(b =>
            b.AddMigrationStore("same", _ => new InMemoryContentStore())
                .AddMigrationAssetStore("same", _ => new InMemoryAssetStore())
        );

        _ = sp.GetRequiredService<IOptions<MigrationRegistryOptions>>().Value;

        _ = await Assert.That(Service(sp).GetStores().Count).IsEqualTo(2);
    }

    [Test]
    public async Task AddMigrationStore_DoesNotReplaceTheUnkeyedStores()
    {
        var site = new InMemoryContentStore();
        var assets = new InMemoryAssetStore();
        using var sp = Build(b =>
        {
            _ = b.Services.AddSingleton<IContentStore>(site).AddSingleton<IAssetStore>(assets);
            _ = b.AddMigrationStore("other", _ => new InMemoryContentStore())
                .AddMigrationAssetStore("other", _ => new InMemoryAssetStore());
        });

        _ = await Assert.That(sp.GetRequiredService<IContentStore>()).IsSameReferenceAs(site);
        _ = await Assert.That(sp.GetRequiredService<IAssetStore>()).IsSameReferenceAs(assets);
    }

    [Test]
    public async Task AddMigrationStore_NullArguments_Throw()
    {
        var builder = new ServiceCollection().AddForgeCms();

        _ = await Assert.That(() => builder.AddMigrationStore("x", null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(() => builder.AddMigrationAssetStore("x", null!)).Throws<ArgumentNullException>();
        _ = await Assert
            .That(() => MigrationBuilderExtensions.AddMigrationStore(null!, "x", _ => new InMemoryContentStore()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task MigrateContent_UnknownStore_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(b => b.AddMigrationStore("a", _ => new InMemoryContentStore()));

        var source = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("missing", "a", ["docs"], null, ct))
            .Throws<UnknownMigrationStoreException>();
        var target = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("a", "missing", ["docs"], null, ct))
            .Throws<UnknownMigrationStoreException>();

        _ = await Assert.That(source!.StoreName).IsEqualTo("missing");
        _ = await Assert.That(source.ParamName).IsEqualTo("source");
        _ = await Assert.That(target!.ParamName).IsEqualTo("target");
    }

    [Test]
    public async Task MigrateContent_NameOfOtherKind_IsUnknown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(b =>
            b.AddMigrationStore("c", _ => new InMemoryContentStore())
                .AddMigrationAssetStore("a", _ => new InMemoryAssetStore())
        );

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("c", "a", ["docs"], null, ct))
            .Throws<UnknownMigrationStoreException>();
        _ = await Assert
            .That(async () => await Service(sp).MigrateAssetsAsync("a", "c", null, ct))
            .Throws<UnknownMigrationStoreException>();
    }

    [Test]
    [Arguments("a", "a")]
    [Arguments("", "a")]
    [Arguments("a", " ")]
    public async Task Migrate_InvalidNames_Throw(string source, string target)
    {
        using var sp = Build(b =>
            b.AddMigrationStore("a", _ => new InMemoryContentStore())
                .AddMigrationAssetStore("a", _ => new InMemoryAssetStore())
        );

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync(source, target, ["docs"]))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await Service(sp).MigrateAssetsAsync(source, target))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Migrate_TwoNamesForOneInstance_Throws()
    {
        var shared = new InMemoryContentStore();
        using var sp = Build(b => b.AddMigrationStore("a", _ => shared).AddMigrationStore("b", _ => shared));

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("a", "b", ["docs"]))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task MigrateContent_DefaultOptions_IsDryRunAndWritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, "docs/a.md", "docs/b.md");
        var target = new CountingContentStore(new InMemoryContentStore(), throwOnWrite: true);
        using var sp = Build(b => b.AddMigrationStore("s", _ => source).AddMigrationStore("t", _ => target));

        var report = await Service(sp).MigrateContentAsync("s", "t", ["docs"], ct: ct);

        _ = await Assert.That(report.DryRun).IsTrue();
        _ = await Assert.That(report.Copied).IsEqualTo(2);
        _ = await Assert.That(target.Writes).IsEqualTo(0);
    }

    [Test]
    public async Task MigrateAssets_DefaultOptions_IsDryRunAndWritesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryAssetStore();
        using (var stream = new MemoryStream([1, 2, 3]))
        {
            _ = await source.SaveAsync(new AssetPath("media/a.bin"), stream, "application/octet-stream", null, ct);
        }

        var target = new CountingAssetStore(new InMemoryAssetStore(), throwOnWrite: true);
        using var sp = Build(b => b.AddMigrationAssetStore("s", _ => source).AddMigrationAssetStore("t", _ => target));

        var report = await Service(sp).MigrateAssetsAsync("s", "t", ct: ct);

        _ = await Assert.That(report.DryRun).IsTrue();
        _ = await Assert.That(report.Copied).IsEqualTo(1);
        _ = await Assert.That(target.Writes).IsEqualTo(0);
    }

    [Test]
    public async Task MigrateContent_RealRun_DelegatesAndVerifies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, "docs/a.md", "blog/b.md");
        var target = new InMemoryContentStore();
        using var sp = Build(b => b.AddMigrationStore("s", _ => source).AddMigrationStore("t", _ => target));

        var report = await Service(sp)
            .MigrateContentAsync("s", "t", ["docs"], new MigrationOptions { DryRun = false }, ct);

        _ = await Assert.That(report.DryRun).IsFalse();
        _ = await Assert.That(report.Copied).IsEqualTo(1);
        _ = await Assert.That(report.Verified).IsTrue();
        _ = await Assert.That(await target.GetAsync(new ContentPath("docs/a.md"), ct)).IsNotNull();
        _ = await Assert.That(await target.GetAsync(new ContentPath("blog/b.md"), ct)).IsNull();
    }

    [Test]
    public async Task MigrateContent_NullCollections_UsesTheSiteConfiguration(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, "docs/a.md", "blog/b.md", "other/c.md");
        var target = new InMemoryContentStore();
        using var sp = Build(
            b => b.AddMigrationStore("s", _ => source).AddMigrationStore("t", _ => target),
            new FixedSite("docs", "blog")
        );

        var report = await Service(sp).MigrateContentAsync("s", "t", null, new MigrationOptions { DryRun = false }, ct);

        _ = await Assert.That(report.SourceCount).IsEqualTo(2);
        _ = await Assert.That(report.Copied).IsEqualTo(2);
    }

    [Test]
    public async Task MigrateContent_NullCollectionsWithoutSiteConfiguration_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var sp = Build(b =>
            b.AddMigrationStore("s", _ => new InMemoryContentStore())
                .AddMigrationStore("t", _ => new InMemoryContentStore())
        );

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("s", "t", null, null, ct))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task MigrateContent_ReportsProgressOncePerItemInOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, "docs/a.md", "docs/b.md", "docs/c.md");
        using var sp = Build(b =>
            b.AddMigrationStore("s", _ => source).AddMigrationStore("t", _ => new InMemoryContentStore())
        );
        var progress = new ListProgress<MigrationProgress>();

        _ = await Service(sp)
            .MigrateContentAsync("s", "t", ["docs"], new MigrationOptions { DryRun = false, Progress = progress }, ct);

        _ = await Assert.That(progress.Items.Select(p => p.Processed)).IsEquivalentTo([1, 2, 3]);
        _ = await Assert.That(progress.Items.Select(p => p.Total ?? -1)).IsEquivalentTo([3, 3, 3]);
        _ = await Assert.That(progress.Items.Select(p => p.Path).Distinct().Count()).IsEqualTo(3);
    }

    [Test]
    public async Task MigrateContent_CancelledMidRun_KeepsCopiedItemsAndResumes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = await SeedAsync(ct, "docs/a.md", "docs/b.md", "docs/c.md", "docs/d.md");
        var target = new InMemoryContentStore();
        using var sp = Build(b => b.AddMigrationStore("s", _ => source).AddMigrationStore("t", _ => target));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var progress = new ListProgress<MigrationProgress>
        {
            OnReport = p =>
            {
                if (p.Processed == 2)
                {
                    cts.Cancel();
                }
            },
        };
        var real = new MigrationOptions { DryRun = false, Progress = progress };

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("s", "t", ["docs"], real, cts.Token))
            .Throws<OperationCanceledException>();
        var copiedBefore = (await target.QueryAsync(new ContentQuery("docs", 100, IncludeDrafts: true), ct)).TotalCount;
        var resumed = await Service(sp)
            .MigrateContentAsync("s", "t", ["docs"], new MigrationOptions { DryRun = false }, ct);

        _ = await Assert.That(copiedBefore).IsEqualTo(1);
        _ = await Assert.That(resumed.Skipped).IsEqualTo(1);
        _ = await Assert.That(resumed.Copied).IsEqualTo(3);
        _ = await Assert.That(resumed.Verified).IsTrue();
    }

    [Test]
    public async Task MigrateAssets_ProgressAndCancellationAndResume(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryAssetStore();
        foreach (var name in new[] { "a", "b", "c" })
        {
            using var stream = new MemoryStream([(byte)name[0]]);
            _ = await source.SaveAsync(
                new AssetPath($"media/{name}.bin"),
                stream,
                "application/octet-stream",
                null,
                ct
            );
        }

        var target = new InMemoryAssetStore();
        using var sp = Build(b => b.AddMigrationAssetStore("s", _ => source).AddMigrationAssetStore("t", _ => target));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var progress = new ListProgress<MigrationProgress>
        {
            OnReport = p =>
            {
                if (p.Processed == 2)
                {
                    cts.Cancel();
                }
            },
        };

        _ = await Assert
            .That(async () =>
                await Service(sp)
                    .MigrateAssetsAsync(
                        "s",
                        "t",
                        new MigrationOptions { DryRun = false, Progress = progress },
                        cts.Token
                    )
            )
            .Throws<OperationCanceledException>();
        var resumed = await Service(sp).MigrateAssetsAsync("s", "t", new MigrationOptions { DryRun = false }, ct);

        _ = await Assert.That(progress.Items.Select(p => p.Processed)).IsEquivalentTo([1, 2]);
        _ = await Assert.That(progress.Items.All(p => p.Total == 3)).IsTrue();
        _ = await Assert.That(resumed.Skipped).IsEqualTo(1);
        _ = await Assert.That(resumed.Copied).IsEqualTo(2);
        _ = await Assert.That(resumed.Verified).IsTrue();
    }

    [Test]
    public async Task Factory_IsCalledOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var calls = 0;
        using var sp = Build(b =>
            b.AddMigrationStore("s", _ =>
                {
                    calls++;
                    return new InMemoryContentStore();
                })
                .AddMigrationStore("t", _ => new InMemoryContentStore())
        );

        _ = await Service(sp).MigrateContentAsync("s", "t", ["docs"], null, ct);
        _ = await Service(sp).MigrateContentAsync("s", "t", ["docs"], null, ct);

        _ = await Assert.That(calls).IsEqualTo(1);
    }

    [Test]
    public async Task Migrate_CancelledToken_Throws()
    {
        using var sp = Build(b =>
            b.AddMigrationStore("s", _ => new InMemoryContentStore())
                .AddMigrationStore("t", _ => new InMemoryContentStore())
        );
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await Service(sp).MigrateContentAsync("s", "t", ["docs"], null, cts.Token))
            .Throws<OperationCanceledException>();
    }
}
