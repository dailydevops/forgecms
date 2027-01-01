namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.StaticOnDemand;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsCachingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeCaching(this IServiceCollection services)
    {
        services.TryAddSingleton<IHybridCacheSerializer<CachedPage>, CachedPage.Serializer>();
        services.TryAddSingleton<PageCache>();
        services.TryAddSingleton<ISiteCacheInvalidator>(sp => new SiteCacheInvalidator(
            sp.GetRequiredService<StaticPageStore>(),
            sp.GetRequiredService<HybridCache>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ILogger<SiteCacheInvalidator>>()
        ));
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, ForgeCacheInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, ForgeCacheInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, ForgeCacheInvalidator>(),
        ]);
        return services;
    }
}
