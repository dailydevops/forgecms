namespace NetEvolve.ForgeCMS.StaticOnDemand;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Removes the stored pages on every change. In doubt all of them: menus and overviews of other pages depend on the change.
/// It then clears the page cache once more, so that a page that was read from a not yet deleted file in the meantime
/// cannot stay in memory, whatever the order of the handlers is.
/// </summary>
internal sealed partial class StaticPageInvalidator(
    StaticPageStore store,
    HybridCache cache,
    ILogger<StaticPageInvalidator> logger
) : IEventHandler<ContentChanged>, IEventHandler<AssetChanged>, IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken) =>
        ClearAsync(cancellationToken);

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) => ClearAsync(cancellationToken);

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) =>
        ClearAsync(cancellationToken);

    private async Task ClearAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!store.IsActive)
        {
            return;
        }

        store.Clear();
        try
        {
            await cache.RemoveByTagAsync(PageCacheKeys.All, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailure(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The page cache could not be cleared after the stored pages were removed."
    )]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
