namespace NetEvolve.ForgeCMS.PostgreSql.Content;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.PostgreSql.Routing;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>Registration of the PostgreSQL content store on the ForgeCMS builder.</summary>
public static class PostgreSqlBuilderExtensions
{
    /// <summary>The name under which the PostgreSQL content store is registered for migration.</summary>
    public const string MigrationStoreName = "postgresql";

    /// <summary>
    /// Registers an <see cref="NpgsqlDataSource"/> for <paramref name="connectionString"/> (owned and disposed by the
    /// container; an already registered data source is kept) and the content store, see
    /// <see cref="AddPostgreSqlContentStore(IForgeCmsBuilder, Action{PostgreSqlContentOptions}?)"/>.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="connectionString">The connection string of the migrated database.</param>
    /// <param name="configure">Optional delegate that configures <see cref="PostgreSqlContentOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlContentStore(
        this IForgeCmsBuilder builder,
        string connectionString,
        Action<PostgreSqlContentOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        builder.Services.TryAddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        return builder.AddPostgreSqlContentStore(configure);
    }

    /// <summary>
    /// Registers <see cref="PostgreSqlContentStore"/> as a singleton (owned by the container) and as
    /// <see cref="IContentStore"/> and <see cref="IContentRevisionStore"/> (neither when another content store is
    /// already registered). With them it registers the <see cref="IContentRouteIndex"/> over the database, built when the
    /// host starts (it needs an <see cref="ISiteConfigurationProvider"/> and a migrated database). It needs a registered <see cref="NpgsqlDataSource"/>; the site configuration is used
    /// when an <see cref="ISiteConfigurationProvider"/> is registered. The store is also registered for migration under
    /// <see cref="MigrationStoreName"/>; the factory resolves the singleton, so the container disposes what it created.
    /// The database is not migrated here: call <see cref="Schema.PostgreSqlSchema.MigrateAsync"/> at startup.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="configure">Optional delegate that configures <see cref="PostgreSqlContentOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddPostgreSqlContentStore(
        this IForgeCmsBuilder builder,
        Action<PostgreSqlContentOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        var options = services.AddOptions<PostgreSqlContentOptions>();
        if (configure is not null)
        {
            _ = options.Configure(configure);
        }

        services.TryAddSingleton(sp => new PostgreSqlContentStore(
            sp.GetRequiredService<NpgsqlDataSource>(),
            sp.GetRequiredService<IOptions<PostgreSqlContentOptions>>().Value,
            sp.GetService<ISiteConfigurationProvider>()
        ));
        // Only beside our own content store: the history of a store that is a mere migration target must not show.
        if (!services.Any(d => d.ServiceType == typeof(IContentStore)))
        {
            _ = services.AddSingleton<IContentStore>(sp => sp.GetRequiredService<PostgreSqlContentStore>());
            services.TryAddSingleton<IContentRevisionStore>(sp => sp.GetRequiredService<PostgreSqlContentStore>());
            AddRouteIndex(services);
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IProtectedDirectoryProvider, PostgreSqlProtectedDirectoryProvider>()
            );
        }

        if (!HasMigrationStore(services))
        {
            _ = builder.AddMigrationStore(
                MigrationStoreName,
                sp => sp.GetRequiredService<PostgreSqlContentStore>(),
                "PostgreSQL database"
            );
        }

        return builder;
    }

    // Pages are routed from the store that holds them. Without a site configuration there are no collections and so no
    // index: the factory then answers null, as if nothing were registered.
    private static void AddRouteIndex(IServiceCollection services)
    {
        services.TryAddSingleton(sp => new PostgreSqlRouteSource(
            sp.GetRequiredService<NpgsqlDataSource>(),
            sp.GetRequiredService<ISiteConfigurationProvider>(),
            sp.GetService<IAssetStore>(),
            sp.GetService<ContentTypeRegistry>(),
            sp.GetService<IContentDiagnosticsSink>(),
            sp.GetService<ILogger<PostgreSqlContentStore>>() ?? (ILogger)NullLogger.Instance
        ));
        services.TryAddSingleton<IContentRouteIndex>(sp =>
        {
            if (sp.GetService<ISiteConfigurationProvider>() is not { } configuration)
            {
                return null!;
            }

            var source = sp.GetRequiredService<PostgreSqlRouteSource>();
            return new ContentRouteTable(
                configuration,
                sp.GetService<ILogger<PostgreSqlContentStore>>() ?? (ILogger)NullLogger.Instance,
                sp.GetService<ReservedPrefixSet>(),
                source.Read,
                source.Run,
                source.ReloadAsync
            );
        });
        services.TryAddSingleton(sp => new PostgreSqlRouteRefresh(
            sp,
            sp.GetService<ILogger<PostgreSqlRouteRefresh>>() ?? NullLogger<PostgreSqlRouteRefresh>.Instance
        ));
        _ = services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<PostgreSqlRouteRefresh>());
        _ = services.AddSingleton<IEventHandler<AssetChanged>>(sp => sp.GetRequiredService<PostgreSqlRouteRefresh>());
        _ = services.AddSingleton<IEventHandler<SiteConfigurationChanged>>(sp =>
            sp.GetRequiredService<PostgreSqlRouteRefresh>()
        );
    }

    private static bool HasMigrationStore(IServiceCollection services) =>
        services.Any(d =>
            d.ServiceType == typeof(MigrationStoreRegistration)
            && d.ImplementationInstance is MigrationStoreRegistration r
            && r.Descriptor.Kind == MigrationStoreKind.Content
            && r.Descriptor.Name == MigrationStoreName
        );
}
