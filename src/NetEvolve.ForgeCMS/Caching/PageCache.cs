namespace NetEvolve.ForgeCMS.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>
/// The page cache on <see cref="HybridCache"/>. A cache failure renders without the cache and logs; an exception of the
/// render itself is not a cache failure and is passed on, so it is never cached.
/// </summary>
internal sealed partial class PageCache(
    HybridCache cache,
    IOptions<ForgeCmsOptions> options,
    IHostEnvironment environment,
    ILogger<PageCache> logger,
    ForgeCmsMeters? meters = null
)
{
    // "Until invalidated": HybridCache has no unlimited expiration, so entries get a very long one.
    private static readonly TimeSpan UntilInvalidated = TimeSpan.FromDays(365);

    private sealed class Failure
    {
        internal bool Render { get; set; }

        internal bool Ran { get; set; }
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
            meters?.CacheRequest(ForgeCmsMeters.Tags.Bypass);
            return await render(ct).ConfigureAwait(false);
        }

        var failure = new Failure();
        try
        {
            var bytes = await cache
                .GetOrCreateAsync(
                    key,
                    (render, failure),
                    static async (state, token) =>
                    {
                        state.failure.Ran = true;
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
            // HybridCache gives no hit signal: a miss is "the render function ran". Of concurrent requests for one key only the first runs it.
            meters?.CacheRequest(failure.Ran ? ForgeCmsMeters.Tags.Miss : ForgeCmsMeters.Tags.Hit);
            return bytes;
        }
        catch (Exception ex) when (!failure.Render && ex is not OperationCanceledException)
        {
            LogCacheFailure(logger, ex);
            meters?.CacheRequest(ForgeCmsMeters.Tags.Error);
            return await render(ct).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache failed; the page is rendered without it.")]
    private static partial void LogCacheFailure(ILogger logger, Exception exception);
}
