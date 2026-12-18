namespace NetEvolve.ForgeCMS.FlatFile.Watching;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Routing;

/// <summary>Registers <see cref="ContentRootWatcher"/> when <see cref="FlatFileOptions.WatchForChanges"/> is on.</summary>
internal static class ContentRootWatcherRegistration
{
    /// <summary>
    /// Adds the watcher as hosted service unless <see cref="FlatFileOptions.WatchForChanges"/> is <see langword="false"/>.
    /// The value is read at registration time from the <c>ForgeCms</c> section of the registered
    /// <see cref="IConfiguration"/> (as far as it is filled by then) and the <paramref name="configure"/> delegate.
    /// </summary>
    public static void AddContentRootWatcher(IServiceCollection services, Action<FlatFileOptions>? configure)
    {
        var options = new FlatFileOptions();
        (services.LastOrDefault(d => d.ServiceType == typeof(IConfiguration))?.ImplementationInstance as IConfiguration)
            ?.GetSection("ForgeCms")
            .Bind(options);
        configure?.Invoke(options);
        if (!options.WatchForChanges)
        {
            return;
        }

        _ = services.AddHostedService(sp => new ContentRootWatcher(
            sp.GetRequiredService<PathGuard>(),
            sp.GetRequiredService<SiteConfigurationLoader>(),
            sp.GetRequiredService<FlatFileContentStore>(),
            sp.GetRequiredService<FlatFileContentRouteIndex>(),
            sp.GetRequiredService<IAssetStore>() as FlatFileAssetStore,
            sp.GetRequiredService<IOptions<FlatFileOptions>>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ILogger<ContentRootWatcher>>()
        ));
    }
}
