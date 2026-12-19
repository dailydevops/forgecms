namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.ReadingAids;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Clears the reading-aid snapshots and the page cache by tag when content, assets or configuration change. Changed content clears its page, the documents, the
/// overviews and menus of its collection and the pages its section files cascade into; changed configuration and assets
/// clear everything.
/// </summary>
internal sealed partial class ForgeCacheInvalidator(
    HybridCache cache,
    ReadingAidsCache readingAids,
    IServiceProvider services,
    ILogger<ForgeCacheInvalidator> logger
) : IEventHandler<ContentChanged>, IEventHandler<AssetChanged>, IEventHandler<SiteConfigurationChanged>
{
    public Task HandleAsync(ContentChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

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
                .. IsProfile(path) ? [PageCacheKeys.All] : Array.Empty<string>(),
            ];
        }

        return RemoveAsync(tags, cancellationToken);
    }

    private static bool IsProfile(string path)
    {
        var segments = path.Split('/', 3);
        return segments[0] == AuthorMap.Folder || (segments.Length > 2 && segments[1] == AuthorMap.Folder);
    }

    public Task HandleAsync(AssetChanged message, CancellationToken cancellationToken) =>
        RemoveAsync([PageCacheKeys.All], cancellationToken);

    public Task HandleAsync(SiteConfigurationChanged message, CancellationToken cancellationToken) =>
        RemoveAsync([PageCacheKeys.All], cancellationToken);

    private async Task RemoveAsync(string[] tags, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // The snapshots go first and in this handler: events are dispatched in parallel, and a page rendered between
        // the two drops would be cached with the old neighbours, series and related posts.
        readingAids.Clear();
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

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache could not be invalidated.")]
    private static partial void LogInvalidationFailure(ILogger logger, Exception exception);
}
