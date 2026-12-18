namespace NetEvolve.ForgeCMS.StaticOnDemand;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsStaticOnDemandServiceCollectionExtensions
{
    // Always registered, inactive until a directory is configured and validated at start.
    internal static IServiceCollection AddForgeStaticOnDemand(this IServiceCollection services)
    {
        services.TryAddSingleton<StaticPageStore>();
        services.TryAddScoped<StaticPageLayer>();
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IHostedService, StaticPageStartup>(),
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, StaticPageInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, StaticPageInvalidator>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, StaticPageInvalidator>(),
        ]);
        return services;
    }
}
