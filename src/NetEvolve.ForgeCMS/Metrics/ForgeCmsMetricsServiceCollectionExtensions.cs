namespace NetEvolve.ForgeCMS.Metrics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Metrics;

internal static class ForgeCmsMetricsServiceCollectionExtensions
{
    // The in-memory store is the default; a store the host registers wins.
    internal static IServiceCollection AddForgeMetrics(this IServiceCollection services)
    {
        services.TryAddSingleton<IMetricsStore, InMemoryMetricsStore>();
        return services;
    }
}
