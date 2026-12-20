namespace NetEvolve.ForgeCMS.Telemetry;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Search;

internal static class ForgeCmsTracingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeTracing(this IServiceCollection services)
    {
        // A plain ServiceCollection has no ActivitySourceFactory; AddTracing registers it once (a host has it already).
        _ = services.AddTracing();
        services.TryAddSingleton<ForgeCmsActivities>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISearchIndexObserver, ActivitySearchIndexObserver>());
        return services;
    }
}
