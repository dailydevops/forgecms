namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsCachingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeCaching(this IServiceCollection services)
    {
        services.TryAddSingleton<PageCache>();
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, ForgeCacheInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, ForgeCacheInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, ForgeCacheInvalidator>(),
        ]);
        return services;
    }
}
