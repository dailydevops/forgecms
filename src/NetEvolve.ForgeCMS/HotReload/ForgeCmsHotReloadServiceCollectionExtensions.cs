namespace NetEvolve.ForgeCMS.HotReload;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsHotReloadServiceCollectionExtensions
{
    // Registers nothing unless the host environment is Development. Without a known environment the feature stays off.
    internal static IServiceCollection AddForgeHotReload(this IServiceCollection services)
    {
        if (
            services.LastOrDefault(d => d.ServiceType == typeof(IHostEnvironment))?.ImplementationInstance
                is not IHostEnvironment environment
            || !environment.IsDevelopment()
        )
        {
            return services;
        }

        services.TryAddSingleton<HotReloadHub>();
        services.TryAddSingleton<IRootComponentProvider, HotReloadRootProvider>();
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, HotReloadHandler>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, HotReloadHandler>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, HotReloadHandler>(),
        ]);
        return services;
    }
}
