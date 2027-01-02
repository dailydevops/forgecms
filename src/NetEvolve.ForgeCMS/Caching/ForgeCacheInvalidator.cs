namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Settings;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Clears the page cache by tag when content, assets or configuration change. Changed content clears its page, the documents, the
/// overviews and menus of its collection and the pages its section files cascade into; a changed term count clears the content
/// pages with terms; changed configuration and assets
/// clear everything, and so does content that takes or releases <c>/feed.xml</c> or <c>/rss.xml</c> (every page links them).
/// </summary>
internal sealed partial class ForgeCacheInvalidator(
    HybridCache cache,
    IServiceProvider services,
    ILogger<ForgeCacheInvalidator> logger
) : IEventHandler<ContentChanged>, IEventHandler<AssetChanged>, IEventHandler<SiteConfigurationChanged>
{
    private const string FeedAddress = "/feed.xml";
    private const string RssAddress = "/rss.xml";

    // Static, so that the invalidator owns nothing disposable; the one instance of a host is all that contends for it.
    private static readonly SemaphoreSlim FeedGate = new(1, 1);

    // Whether the two feed addresses are occupied by content, as of the last event; null while unknown (before the
    // first event and after a failed lookup), which counts as a change.
    private (bool Feed, bool Rss)? _occupied;

    public async Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var feedChanged = await FeedAddressChangedAsync(cancellationToken).ConfigureAwait(false);
        var termsChanged = await TermCountsChangedAsync(cancellationToken).ConfigureAwait(false);
        var path = message.Path.Value;
        string[] tags;
        using (var scope = services.CreateScope())
        {
            var site = scope.ServiceProvider.GetService<ISiteConfigurationProvider>()?.Current;
            var collection = site
                ?.Collections.Where(c => path == c.Folder || path.StartsWith(c.Folder + "/", StringComparison.Ordinal))
                .OrderByDescending(c => c.Folder.Length)
                .FirstOrDefault();
            // Content outside every collection is not expected; clearing everything is the safe answer.
            tags =
            [
                PageCacheKeys.Content(message.ContentId),
                PageCacheKeys.Section(path),
                PageCacheKeys.Documents,
                collection is null ? PageCacheKeys.All : PageCacheKeys.Collection(collection.Name),
                PageCacheKeys.Terms,
                PageCacheKeys.Authors,
                // The author box of every post shows the profile: a changed profile clears everything.
                .. IsProfile(path) || feedChanged ? [PageCacheKeys.All] : Array.Empty<string>(),
                .. termsChanged ? [PageCacheKeys.TermCounts] : Array.Empty<string>(),
            ];
        }

        ClearReadingAids();
        await RemoveAsync(tags, cancellationToken).ConfigureAwait(false);
    }

    // Resolve, compare and store behind one gate: events arrive in parallel, and a change must be seen exactly once.
    private async Task<bool> FeedAddressChangedAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await FeedGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            (bool, bool)? now;
            try
            {
                using var scope = services.CreateScope();
                var index = scope.ServiceProvider.GetService<IContentRouteIndex>()
                    ?? throw new InvalidOperationException("No route index is registered.");
                now = (
                    !DocumentRegistry.IsFree(await index.ResolveAsync(FeedAddress, ct).ConfigureAwait(false)),
                    !DocumentRegistry.IsFree(await index.ResolveAsync(RssAddress, ct).ConfigureAwait(false))
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Without an answer everything is cleared and the state stays unknown.
                LogFeedLookupFailure(logger, ex);
                _occupied = null;
                return true;
            }

            var changed = _occupied != now;
            _occupied = now;
            return changed;
        }
        finally
        {
            _ = FeedGate.Release();
        }
    }

    private async Task<bool> TermCountsChangedAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (services.GetService<ShownTerms>() is not { } shown)
        {
            return false;
        }

        try
        {
            using var scope = services.CreateScope();
            var index = scope.ServiceProvider.GetService<IContentRouteIndex>()
                ?? throw new InvalidOperationException("No route index is registered.");
            return await shown.AnyOutdatedAsync(index, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogTermLookupFailure(logger, ex);
            return true;
        }
    }

    // The reading-aid snapshots go before the page-cache tags: a page rendered between the two drops would otherwise be
    // cached with the old neighbours. Remaining window: a render that started before this clear and ends after the tag removal.
    private void ClearReadingAids() => services.GetService<ReadingAids.ReadingAidsCache>()?.Clear();

    private static bool IsProfile(string path)
    {
        var segments = path.Split('/', 3);
        return segments[0] == AuthorMap.Folder || (segments.Length > 2 && segments[1] == AuthorMap.Folder);
    }

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) =>
        RemoveAsync([PageCacheKeys.All], cancellationToken);

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Before the pages go: one rendered right after must not see settings read before the change.
        services.GetService<SiteSettingsService>()?.Invalidate();
        ClearReadingAids();
        return RemoveAsync([PageCacheKeys.All], cancellationToken);
    }

    private async Task RemoveAsync(string[] tags, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await cache.RemoveByTagAsync(tags, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Publishing a change must not fail because the cache is down; the entries expire on their own.
            LogInvalidationFailure(logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The feed addresses could not be looked up; the whole page cache is cleared."
    )]
    private static partial void LogFeedLookupFailure(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The term counts could not be read; the cached pages with terms are cleared."
    )]
    private static partial void LogTermLookupFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache could not be invalidated.")]
    private static partial void LogInvalidationFailure(ILogger logger, Exception exception);
}
