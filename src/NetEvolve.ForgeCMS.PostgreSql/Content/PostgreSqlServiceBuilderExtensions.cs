namespace NetEvolve.ForgeCMS.PostgreSql.Content;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.PostgreSql.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Configuration;
using NetEvolve.ForgeCMS.PostgreSql.Metrics;
using NetEvolve.ForgeCMS.PostgreSql.Search;
using Npgsql;

/// <summary>
/// Registration of the PostgreSQL services besides the content store. Each one replaces the default of the core, needs a
/// registered <see cref="NpgsqlDataSource"/> and does not migrate the database.
/// </summary>
public static class PostgreSqlServiceBuilderExtensions
{
    /// <summary>Registers <see cref="PostgreSqlSearchIndex"/> as <see cref="ISearchIndex"/>.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlSearchIndex(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Services.Replace(
            ServiceDescriptor.Singleton<ISearchIndex>(sp => new PostgreSqlSearchIndex(
                sp.GetRequiredService<NpgsqlDataSource>()
            ))
        );
        return builder;
    }

    /// <summary>
    /// Registers <see cref="PostgreSqlAuditStore"/> as <see cref="IAuditStore"/>. The host then needs no audit directory.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="retentionMonths">The months to keep, or <see langword="null"/> to keep everything.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlAuditStore(this IForgeCmsBuilder builder, int? retentionMonths = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        _ = services.Replace(
            ServiceDescriptor.Singleton(sp => new PostgreSqlAuditStore(
                sp.GetRequiredService<NpgsqlDataSource>(),
                retentionMonths,
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<PostgreSqlAuditStore>>()
            ))
        );
        _ = services.Replace(
            ServiceDescriptor.Singleton<IAuditStore>(sp => sp.GetRequiredService<PostgreSqlAuditStore>())
        );
        return builder;
    }

    /// <summary>Registers <see cref="PostgreSqlMetricsStore"/> as <see cref="IMetricsStore"/>.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="retentionMonths">The months to keep, or <see langword="null"/> to keep everything.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlMetricsStore(this IForgeCmsBuilder builder, int? retentionMonths = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        _ = services.Replace(
            ServiceDescriptor.Singleton(sp => new PostgreSqlMetricsStore(
                sp.GetRequiredService<NpgsqlDataSource>(),
                retentionMonths,
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<PostgreSqlMetricsStore>>()
            ))
        );
        _ = services.Replace(
            ServiceDescriptor.Singleton<IMetricsStore>(sp => sp.GetRequiredService<PostgreSqlMetricsStore>())
        );
        return builder;
    }

    /// <summary>
    /// Registers <see cref="PostgreSqlSiteConfigurationProvider"/> as <see cref="ISiteConfigurationProvider"/> and loads
    /// the row before any hosted service starts; a missing or invalid row fails the start. It cannot be combined with the
    /// flat-file store, which reads the configuration before the row is loaded.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlSiteConfiguration(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        services.TryAddSingleton(sp => new PostgreSqlSiteConfigurationProvider(
            sp.GetRequiredService<NpgsqlDataSource>(),
            sp.GetService<ILogger<PostgreSqlSiteConfigurationProvider>>(),
            sp.GetService<ReservedPrefixSet>()
        ));
        _ = services.Replace(
            ServiceDescriptor.Singleton<ISiteConfigurationProvider>(sp =>
                sp.GetRequiredService<PostgreSqlSiteConfigurationProvider>()
            )
        );
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PostgreSqlSiteConfigurationLoader>());
        return builder;
    }

    // StartingAsync runs before every StartAsync, so no hosted service reads Current before the row is loaded.
    private sealed class PostgreSqlSiteConfigurationLoader(PostgreSqlSiteConfigurationProvider provider)
        : IHostedLifecycleService
    {
        public Task StartingAsync(CancellationToken cancellationToken) => provider.LoadAsync(cancellationToken);

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
