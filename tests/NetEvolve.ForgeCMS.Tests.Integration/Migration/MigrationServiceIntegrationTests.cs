namespace NetEvolve.ForgeCMS.Tests.Integration.Migration;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

/// <summary>Flat file to PostgreSQL through <see cref="IMigrationService"/> with stores registered by name.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class MigrationServiceIntegrationTests(PostgreSqlFixture postgres)
{
    private static ServiceProvider Build(
        string root,
        Action<NetEvolve.ForgeCMS.Abstractions.Hosting.IForgeCmsBuilder>? more = null
    )
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(o => o.ContentRoot = root);
        more?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    [Test]
    public async Task AddFlatFileStore_RegistersBothStoresAsFlatfile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var sp = Build(fixture.Root);

        var stores = sp.GetRequiredService<IMigrationService>().GetStores();

        _ = await Assert
            .That(stores.Select(s => (s.Name, s.Kind)))
            .IsEquivalentTo([("flatfile", MigrationStoreKind.Content), ("flatfile", MigrationStoreKind.Assets)]);
    }

    [Test]
    public async Task AddFlatFileStore_CalledTwice_RegistersTheNamesOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        using var sp = Build(fixture.Root, b => b.AddFlatFileStore(o => o.ContentRoot = fixture.Root));

        _ = await Assert.That(sp.GetRequiredService<IMigrationService>().GetStores().Count).IsEqualTo(2);
    }

    [Test]
    public async Task FlatFileToPostgreSql_ThroughTheService_CopiesContentAndAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using (var truncate = postgres.Content.CreateCommand("TRUNCATE content_item"))
        {
            _ = await truncate.ExecuteNonQueryAsync(ct);
        }

        using var fixture = new FlatFileFixture();
        fixture.Write("docs/guide/start.md", "---\ntitle: Start\norder: 2\n---\nHello body\n");
        fixture.Write("docs/draft.md", "---\ntitle: Draft\ndraft: true\n---\nSecret\n");
        fixture.Write("blog/2030-01-02-news.md", "---\ntitle: News\ndate: 2030-01-02\n---\nNews body\n");
        var pg = new PostgreSqlContentStore(
            postgres.Content,
            new PostgreSqlContentOptions { SlugCollections = ["blog"] }
        );
        var assets = new InMemoryAssetStore();
        using var sp = Build(fixture.Root, b =>
            b.AddMigrationStore("postgres", _ => pg).AddMigrationAssetStore("memory", _ => assets)
        );
        var flat = sp.GetRequiredService<IAssetStore>();
        using (var png = new MemoryStream([1, 2, 3, 4, 5]))
        {
            _ = await flat.SaveAsync(new AssetPath("media/a.png"), png, "image/png", null, ct);
        }

        var service = sp.GetRequiredService<IMigrationService>();
        var plan = await service.MigrateContentAsync("flatfile", "postgres", null, null, ct);
        var run = await service.MigrateContentAsync(
            "flatfile",
            "postgres",
            null,
            new MigrationOptions { DryRun = false },
            ct
        );
        var again = await service.MigrateContentAsync(
            "flatfile",
            "postgres",
            null,
            new MigrationOptions { DryRun = false },
            ct
        );
        var assetRun = await service.MigrateAssetsAsync(
            "flatfile",
            "memory",
            new MigrationOptions { DryRun = false },
            ct
        );

        _ = await Assert.That(plan.DryRun).IsTrue();
        _ = await Assert.That(plan.Copied).IsEqualTo(3);
        _ = await Assert.That(run.Copied).IsEqualTo(3);
        _ = await Assert.That(run.Verified).IsTrue();
        _ = await Assert.That(again.Skipped).IsEqualTo(3);
        _ = await Assert.That(again.Copied).IsEqualTo(0);
        _ = await Assert.That(assetRun.Copied).IsEqualTo(1);
        _ = await Assert.That(assetRun.Verified).IsTrue();
        _ = await Assert.That(sp.GetRequiredService<IContentStore>()).IsTypeOf<FlatFileContentStore>();
    }
}
