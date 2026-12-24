namespace NetEvolve.ForgeCMS.Search;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsSearchServiceCollectionExtensions
{
    // The index of the core is the default; a host may register its own ISearchIndex before AddForgeCms.
    internal static IServiceCollection AddForgeSearch(this IServiceCollection services)
    {
        _ = services.AddOptions<SearchAddressCheck>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<SearchAddressCheck>, SearchAddressValidator>();
        services.TryAddSingleton<SearchSettings>();
        services.TryAddScoped<SearchPage>();
        if (services.Any(d => d.ServiceType == typeof(SearchIndexer)))
        {
            return services;
        }

        services.TryAddSingleton<ISearchIndex, InvertedSearchIndex>();
        _ = services.AddSingleton(sp => new SearchIndexer(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<ISearchIndex>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetServices<ISearchIndexObserver>(),
            sp.GetRequiredService<ILogger<SearchIndexer>>()
        ));
        // A typed factory, so a test host can recognize and leave out the background build.
        _ = services.AddSingleton<IHostedService, SearchIndexer>(sp => sp.GetRequiredService<SearchIndexer>());
        _ = services.AddSingleton<SearchIndexHandler>();
        _ = services.AddSingleton<IEventHandler<ContentChanged>>(sp => sp.GetRequiredService<SearchIndexHandler>());
        _ = services.AddSingleton<IEventHandler<SiteConfigurationChanged>>(sp =>
            sp.GetRequiredService<SearchIndexHandler>()
        );
        return services;
    }
}
