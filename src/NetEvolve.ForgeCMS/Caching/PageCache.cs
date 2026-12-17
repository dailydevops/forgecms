namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>
/// The page cache on <see cref="HybridCache"/>. A cache failure renders without the cache and logs; an exception of the
/// render itself is not a cache failure and is passed on, so it is never cached.
/// </summary>
internal sealed partial class PageCache(
    HybridCache cache,
    IOptions<ForgeCmsOptions> options,
    IHostEnvironment environment,
    ILogger<PageCache> logger
)
{
    // "Until invalidated": HybridCache has no unlimited expiration, so entries get a very long one.
    private static readonly TimeSpan UntilInvalidated = TimeSpan.FromDays(365);

    private sealed class Failure
    {
        internal bool Render { get; set; }
    }

    internal async ValueTask<byte[]> GetOrRenderAsync(
        RenderTarget target,
        SiteConfiguration site,
        Func<CancellationToken, ValueTask<byte[]>> render,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var duration = options.Value.PageCacheDuration ?? UntilInvalidated;
        var key = PageCacheKeys.KeyOf(target, environment.EnvironmentName);
        if (key is null || duration <= TimeSpan.Zero)
        {
            return await render(ct).ConfigureAwait(false);
        }

        var failure = new Failure();
        try
        {
            return await cache
                .GetOrCreateAsync(
                    key,
                    (render, failure),
                    static async (state, token) =>
                    {
                        try
                        {
                            return await state.render(token).ConfigureAwait(false);
                        }
                        catch
                        {
                            state.failure.Render = true;
                            throw;
                        }
                    },
                    new HybridCacheEntryOptions { Expiration = duration, LocalCacheExpiration = duration },
                    PageCacheKeys.TagsOf(target, site),
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (!failure.Render && ex is not OperationCanceledException)
        {
            LogCacheFailure(logger, ex);
            return await render(ct).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache failed; the page is rendered without it.")]
    private static partial void LogCacheFailure(ILogger logger, Exception exception);
}
