namespace NetEvolve.ForgeCMS.ReadingAids;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsReadingAidsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeReadingAids(this IServiceCollection services)
    {
        services.TryAddSingleton<ReadingAidsCache>();
        // Scoped like the page model builder: it reads the stores, which a host may register as scoped.
        services.TryAddScoped<ReadingAidsComputer>();
        services.TryAddEnumerable([
            ServiceDescriptor.Singleton<IEventHandler<ContentChanged>, ReadingAidsHandler>(),
            ServiceDescriptor.Singleton<IEventHandler<SiteConfigurationChanged>, ReadingAidsHandler>(),
        ]);
        return services;
    }
}
