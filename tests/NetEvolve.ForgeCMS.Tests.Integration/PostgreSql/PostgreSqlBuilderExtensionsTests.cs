namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using Npgsql;

/// <summary>Registration of the PostgreSQL content store through <c>AddPostgreSqlContentStore</c>.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlBuilderExtensionsTests(PostgreSqlFixture postgres)
{
    private static ServiceCollection NewServices()
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging();
        return services;
    }

    [Test]
    public async Task AddPostgreSqlContentStore_RegistersOneSingletonUnderBothTypes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = NewServices();
        _ = services.AddSingleton(postgres.Content);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddPostgreSqlContentStore();
        await using var sp = services.BuildServiceProvider();

        var store = sp.GetRequiredService<IContentStore>();

        _ = await Assert.That(store).IsTypeOf<PostgreSqlContentStore>();
        _ = await Assert.That(sp.GetRequiredService<PostgreSqlContentStore>()).IsSameReferenceAs(store);
    }

    [Test]
    public async Task AddPostgreSqlContentStore_RegistersTheMigrationNameOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = NewServices();
        _ = services.AddSingleton(postgres.Content);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddPostgreSqlContentStore().AddPostgreSqlContentStore();
        await using var sp = services.BuildServiceProvider();

        var stores = sp.GetRequiredService<IMigrationService>().GetStores();

        _ = await Assert
            .That(stores.Select(s => (s.Name, s.Kind)))
            .IsEquivalentTo([("postgresql", MigrationStoreKind.Content)]);
    }

    [Test]
    public async Task AddPostgreSqlContentStore_MigrationStoreIsTheContainerSingleton(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = NewServices();
        _ = services.AddSingleton(postgres.Content);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddPostgreSqlContentStore();
        await using var sp = services.BuildServiceProvider();
        var registration = sp.GetServices<MigrationStoreRegistration>().Single();

        var created = registration.Factory(sp);

        _ = await Assert.That(created).IsSameReferenceAs(sp.GetRequiredService<PostgreSqlContentStore>());
    }

    [Test]
    public async Task AddPostgreSqlContentStore_WithConnectionString_ContainerDisposesTheDataSource(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var services = NewServices();
        _ = services.AddForgeCms().UseTempAuditDirectory().AddPostgreSqlContentStore(postgres.ContentConnectionString);
        var sp = services.BuildServiceProvider();
        var dataSource = sp.GetRequiredService<NpgsqlDataSource>();
        _ = await sp.GetRequiredService<IContentStore>().GetAsync(new ContentPath("none/missing.md"), ct);

        await sp.DisposeAsync();

        _ = await Assert.That(async () => await dataSource.OpenConnectionAsync(ct)).Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task AddPostgreSqlContentStore_Configure_AppliesSlugCollections(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = NewServices();
        _ = services.AddSingleton(postgres.Content);
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddPostgreSqlContentStore(o => o.SlugCollections.Add("blog"));
        await using var sp = services.BuildServiceProvider();

        var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PostgreSqlContentOptions>>().Value;

        _ = await Assert.That(options.SlugCollections).IsEquivalentTo(["blog"]);
    }
}
