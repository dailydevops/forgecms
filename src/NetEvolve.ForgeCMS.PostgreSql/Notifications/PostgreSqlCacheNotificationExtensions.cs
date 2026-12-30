namespace NetEvolve.ForgeCMS.PostgreSql.Notifications;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;
using Npgsql;

/// <summary>Registration of the cache invalidation across instances (<c>LISTEN</c>/<c>NOTIFY</c>).</summary>
public static class PostgreSqlCacheNotificationExtensions
{
    /// <summary>
    /// Makes every instance of a site invalidate its local cache when another instance changes content, assets or the site
    /// configuration: each change is sent with <c>pg_notify</c> and replayed on the other instances as the local event.
    /// Requires an <see cref="NpgsqlDataSource"/> and the ForgeCMS core in the same service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddForgePostgreSqlCacheInvalidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(d => d.ServiceType == typeof(InstanceId)))
        {
            return services;
        }

        _ = services.AddSingleton<InstanceId>();
        _ = services.AddSingleton<RemoteEvents>();
        _ = services.AddSingleton<PostgreSqlCacheNotifier>();
        _ = services.AddSingleton<PostgreSqlCacheListener>();
        _ = services.AddSingleton<IEventHandler<ContentChanged>>(sp =>
            sp.GetRequiredService<PostgreSqlCacheNotifier>()
        );
        _ = services.AddSingleton<IEventHandler<AssetChanged>>(sp => sp.GetRequiredService<PostgreSqlCacheNotifier>());
        _ = services.AddSingleton<IEventHandler<SiteConfigurationChanged>>(sp =>
            sp.GetRequiredService<PostgreSqlCacheNotifier>()
        );
        _ = services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<PostgreSqlCacheListener>());
        return services;
    }
}
