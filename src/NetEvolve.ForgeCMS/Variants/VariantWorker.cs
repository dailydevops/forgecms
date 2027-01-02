namespace NetEvolve.ForgeCMS.Variants;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>
/// Runs the queued variant jobs one after another, so at most one image is processed at a time and the processor's own
/// limit for parallel AVIF encodes is never exceeded. At start it compares the placements with the ones of the last complete
/// generation and queues the regeneration of all variants when they differ.
/// </summary>
internal sealed partial class VariantWorker(
    IServiceScopeFactory scopes,
    VariantQueue queue,
    ILogger<VariantWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stoppingToken.ThrowIfCancellationRequested();
        // Let the host finish starting before any image work begins.
        await Task.Yield();
        try
        {
            await QueueRegenerationIfPlacementsChangedAsync(stoppingToken).ConfigureAwait(false);
            await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                await RunAsync(job, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    internal async Task QueueRegenerationIfPlacementsChangedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                // A host without a processor or a store has nothing to generate.
                if (
                    scope.ServiceProvider.GetService<IAssetProcessor>() is null
                    || scope.ServiceProvider.GetService<IAssetStore>() is null
                )
                {
                    return;
                }

                var service = scope.ServiceProvider.GetRequiredService<VariantService>();
                if (await service.PlacementsChangedAsync(cancellationToken).ConfigureAwait(false))
                {
                    queue.Enqueue(new VariantJob(null));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(logger, ex);
        }
    }

    internal async Task RunAsync(VariantJob job, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var service = scope.ServiceProvider.GetRequiredService<VariantService>();
                _ = job.Original is { } original
                    ? await service.GenerateAsync(original, cancellationToken, job.Placement).ConfigureAwait(false)
                    : await service.RegenerateAllAsync(cancellationToken).ConfigureAwait(false);

                // Pages rendered before the variants existed show the original. Also after a partial failure: what
                // was written counts. Bursts are coalesced by the invalidator.
                if (
                    scope.ServiceProvider.GetService<IAssetProcessor>() is not null
                    && scope.ServiceProvider.GetService<ISiteCacheInvalidator>() is { } pages
                )
                {
                    await pages.InvalidateAllAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed job never stops the worker; the next upload, crop save or start retries it.
            LogFailed(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "A variant job failed; it is retried by the next change or start."
    )]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
