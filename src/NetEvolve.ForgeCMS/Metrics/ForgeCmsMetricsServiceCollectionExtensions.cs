namespace NetEvolve.ForgeCMS.Metrics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Metrics;

internal static class ForgeCmsMetricsServiceCollectionExtensions
{
    // The file store is used when a data directory is configured, otherwise the in-memory store; a store the host registers wins.
    internal static IServiceCollection AddForgeMetrics(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IMetricsStore>(provider =>
            provider.GetService<IOptions<ForgeCmsOptions>>()?.Value.Metrics.DataDirectory is { } directory
            && !string.IsNullOrWhiteSpace(directory)
                ? new FileMetricsStore(
                    provider.GetRequiredService<IOptions<ForgeCmsOptions>>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<FileMetricsStore>>()
                )
                : new InMemoryMetricsStore()
        );
        services.TryAddSingleton<PageViewRecorder>();
        // The state for the dashboard: whether counters survive a restart.
        services.TryAddSingleton(provider => new MetricsStorageState(
            provider.GetRequiredService<IMetricsStore>() is FileMetricsStore
        ));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, MetricsService>());
        return services;
    }
}

/// <summary>Tells whether the counters are kept in files (<see langword="true"/>) or in memory only.</summary>
/// <param name="IsPersistent">Whether the counters survive a restart.</param>
internal sealed record MetricsStorageState(bool IsPersistent);
