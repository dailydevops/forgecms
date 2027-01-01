namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.PostgreSql.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Content;
using NetEvolve.ForgeCMS.PostgreSql.Metrics;
using NetEvolve.ForgeCMS.PostgreSql.Search;
using Npgsql;

/// <summary>Registration of the PostgreSQL services. No database is needed: nothing here connects.</summary>
public sealed class PostgreSqlServiceRegistrationTests
{
    private static (IServiceCollection Services, IForgeCmsBuilder Builder) NewHost()
    {
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLogging()
            .AddSingleton(_ => NpgsqlDataSource.Create("Host=localhost;Port=1;Username=synthetic"));
        return (services, services.AddForgeCms());
    }

    [Test]
    public async Task AddPostgreSqlSearchIndex_ReplacesTheDefaultIndex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddPostgreSqlSearchIndex();
        await using var sp = services.BuildServiceProvider();

        _ = await Assert.That(sp.GetRequiredService<ISearchIndex>()).IsTypeOf<PostgreSqlSearchIndex>();
    }

    [Test]
    public async Task AddPostgreSqlAuditStore_ReplacesTheFileStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddPostgreSqlAuditStore(retentionMonths: 24);
        await using var sp = services.BuildServiceProvider();

        var store = sp.GetRequiredService<IAuditStore>();

        _ = await Assert.That(store).IsTypeOf<PostgreSqlAuditStore>();
        _ = await Assert.That(sp.GetRequiredService<PostgreSqlAuditStore>()).IsSameReferenceAs(store);
    }

    [Test]
    public async Task AddPostgreSqlMetricsStore_ReplacesTheDefaultStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddPostgreSqlMetricsStore(retentionMonths: 24);
        await using var sp = services.BuildServiceProvider();

        var store = sp.GetRequiredService<IMetricsStore>();

        _ = await Assert.That(store).IsTypeOf<PostgreSqlMetricsStore>();
        _ = await Assert.That(sp.GetRequiredService<PostgreSqlMetricsStore>()).IsSameReferenceAs(store);
    }

    [Test]
    public async Task AddPostgreSqlSiteConfiguration_RegistersOneProviderAndOneLoader(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddPostgreSqlSiteConfiguration().AddPostgreSqlSiteConfiguration();
        await using var sp = services.BuildServiceProvider();

        var provider = sp.GetRequiredService<ISiteConfigurationProvider>();

        _ = await Assert.That(provider).IsTypeOf<PostgreSqlSiteConfigurationProvider>();
        _ = await Assert.That(sp.GetRequiredService<PostgreSqlSiteConfigurationProvider>()).IsSameReferenceAs(provider);
        _ = await Assert
            .That(sp.GetServices<IHostedService>().Count(s => s.GetType().Name == "PostgreSqlSiteConfigurationLoader"))
            .IsEqualTo(1);
    }

    [Test]
    public async Task AddPostgreSqlContentStore_RegistersTheRevisionStoreOfTheSameInstance(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddPostgreSqlContentStore();
        await using var sp = services.BuildServiceProvider();

        _ = await Assert
            .That(sp.GetService<IContentRevisionStore>())
            .IsSameReferenceAs(sp.GetRequiredService<IContentStore>());
    }

    [Test]
    public async Task AddPostgreSqlContentStore_BesideAnotherContentStore_ShowsNoForeignHistory(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (services, builder) = NewHost();
        _ = builder.AddFlatFileStore().AddPostgreSqlContentStore();

        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(IContentRevisionStore))).IsFalse();
    }
}
