namespace NetEvolve.ForgeCMS.Metrics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Search;

internal static class ForgeCmsMetricsServiceCollectionExtensions
{
    // The file store is used when a data directory is configured, otherwise the in-memory store; a store the host registers wins.
    internal static IServiceCollection AddForgeMetrics(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        // A plain ServiceCollection has no IMeterFactory; AddMetrics registers it once (a host has it already).
        _ = services.AddMetrics();
        services.TryAddSingleton<ForgeCmsMeters>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISearchIndexObserver, MeterSearchIndexObserver>());
        services.TryAddSingleton<IMetricsStore>(provider =>
            provider.GetService<IOptions<ForgeCmsOptions>>()?.Value.Metrics.DataDirectory is { } directory
            && !string.IsNullOrWhiteSpace(directory)
                ? new FileMetricsStore(
                    provider.GetRequiredService<IOptions<ForgeCmsOptions>>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<FileMetricsStore>>(),
                    provider.GetService<IContentDiagnosticsSink>()
                )
                : new InMemoryMetricsStore()
        );
        services.TryAddSingleton<PageViewRecorder>();
        // The state for the dashboard: whether counters survive a restart.
        services.TryAddSingleton(provider => new MetricsStorageState(
            provider.GetRequiredService<IMetricsStore>() is not InMemoryMetricsStore
        ));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, MetricsService>());
        return services;
    }
}
