namespace NetEvolve.ForgeCMS.Metrics;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Export;

/// <summary>
/// Validates the options at start (a wrong value or a forbidden directory stops the host), prepares the file store, hands
/// the pending page views to the store every <see cref="FlushInterval"/> and once more when the host stops.
/// </summary>
internal sealed partial class MetricsService(
    IOptions<ForgeCmsOptions> options,
    IMetricsStore store,
    PageViewRecorder recorder,
    TimeProvider time,
    IServiceProvider provider
) : IHostedService, IDisposable
{
    internal static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(60);

    private ITimer? _timer;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var metrics = options.Value.Metrics;
        if (metrics.RetentionMonths is < 1 or > MetricsOptions.MaxRetentionMonths)
        {
            throw new InvalidOperationException(
                $"ForgeCmsOptions.Metrics.RetentionMonths must be from 1 to {MetricsOptions.MaxRetentionMonths}, or null to keep everything."
            );
        }

        if (
            metrics.RetentionMonths is not null
            && store is not (FileMetricsStore or InMemoryMetricsStore)
            && provider.GetService<ILogger<MetricsService>>() is { } logger
        )
        {
            LogRetentionIgnored(logger, store.GetType().Name);
        }

        if (!string.IsNullOrWhiteSpace(metrics.DataDirectory))
        {
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var full = OutputDirectoryGuard.Validate(
                metrics.DataDirectory,
                "metrics directory",
                "The metrics store",
                provider.GetRequiredService<IConfiguration>(),
                environment,
                provider,
                nameof(MetricsOptions.DataDirectory),
                Guarded(environment),
                isMetricsDirectory: true
            );
            if (store is FileMetricsStore file)
            {
                file.Initialize(full);
            }
        }

        // A tick that is still running when the next one comes does no harm: flushes are serialized by the recorder.
        _timer = time.CreateTimer(
            _ => _ = recorder.FlushAsync(CancellationToken.None),
            null,
            FlushInterval,
            FlushInterval
        );
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_timer is { } timer)
        {
            await timer.DisposeAsync().ConfigureAwait(false);
            _timer = null;
        }

        // Waits for a flush that is still running, then stores what is left.
        _ = await recorder.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _timer?.Dispose();

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Metrics.RetentionMonths is not applied to the metrics store '{Store}'; set the retention on that store."
    )]
    private static partial void LogRetentionIgnored(ILogger logger, string store);

    // The web root as the host configured it, the default one even if the folder does not exist yet, and the cache of static on demand.
    private List<string> Guarded(IHostEnvironment environment)
    {
        var guarded = new List<string> { Path.Combine(environment.ContentRootPath, "wwwroot") };
        if (provider.GetService<IWebHostEnvironment>() is { WebRootPath: { Length: > 0 } web })
        {
            guarded.Add(web);
        }

        if (options.Value.StaticOnDemand.Directory is { Length: > 0 } cache && !string.IsNullOrWhiteSpace(cache))
        {
            guarded.Add(Path.GetFullPath(cache));
        }

        return guarded;
    }
}
