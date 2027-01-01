namespace NetEvolve.ForgeCMS.Caching;

using System.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Telemetry;

/// <summary>
/// The page cache on <see cref="HybridCache"/>. A cache failure renders without the cache and logs; an exception of the
/// render itself is not a cache failure and is passed on, so it is never cached.
/// </summary>
internal sealed partial class PageCache(
    HybridCache cache,
    IOptions<ForgeCmsOptions> options,
    IHostEnvironment environment,
    ILogger<PageCache> logger,
    ForgeCmsMeters? meters = null,
    ForgeCmsActivities? activities = null
)
{
    // "Until invalidated": HybridCache has no unlimited expiration, so entries get a very long one.
    private static readonly TimeSpan UntilInvalidated = TimeSpan.FromDays(365);

    // The key of the mark on a render exception. Requests that joined a render see only the exception, not its state; the
    // value says whether the request that ran the render had already left.
    private const string RenderFailureKey = "NetEvolve.ForgeCMS.RenderFailure";

    private sealed class Failure
    {
        internal bool Ran { get; set; }

        internal Activity? Parent { get; init; }

        internal CancellationToken Owner { get; init; }
    }

    // Every request has a span; the render runs inside it, so the render span is its child. The result is the attribute.
    internal async ValueTask<ReadOnlyMemory<byte>> GetOrRenderAsync(
        RenderTarget target,
        SiteConfiguration site,
        Func<CancellationToken, ValueTask<byte[]>> render,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var activity = activities?.Start(ForgeCmsActivities.Spans.PageCache);
        try
        {
            var (bytes, result) = await GetOrRenderCoreAsync(target, site, render, ct).ConfigureAwait(false);
            activities?.Stop(activity, result: result, error: result == ForgeCmsMeters.Tags.Error);
            return bytes;
        }
        catch (Exception ex)
        {
            // A render failure ends the span as an error; a cancellation does not.
            activities?.Stop(activity, error: ex is not OperationCanceledException);
            throw;
        }
    }

    private async ValueTask<(ReadOnlyMemory<byte> Bytes, string Result)> GetOrRenderCoreAsync(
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
            return (await render(ct).ConfigureAwait(false), ForgeCmsMeters.Tags.Bypass);
        }

        var failure = new Failure { Parent = Activity.Current, Owner = ct };
        try
        {
            var page = await cache
                .GetOrCreateAsync(
                    key,
                    (render, failure),
                    static async (state, token) =>
                    {
                        state.failure.Ran = true;
                        // The factory may run detached from the caller's context; the render span is still a child of the cache span.
                        Activity.Current = state.failure.Parent;
                        byte[] rendered;
                        bool temporary;
                        try
                        {
                            (rendered, temporary) = await RenderCacheability
                                .TrackAsync(() => state.render(token))
                                .ConfigureAwait(false);
                        }
                        catch (Exception ex)
                        {
                            ex.Data[RenderFailureKey] = state.failure.Owner.IsCancellationRequested;
                            throw;
                        }

                        // A copy: a renderer that reuses its array must not change the cached page.
                        return temporary
                            ? throw RenderCacheability.Uncacheable(rendered)
                            : new CachedPage((byte[])rendered.Clone());
                    },
                    new HybridCacheEntryOptions { Expiration = duration, LocalCacheExpiration = duration },
                    PageCacheKeys.TagsOf(target, site),
                    ct
                )
                .ConfigureAwait(false);
            // HybridCache gives no hit signal: a miss is "the render function ran". Of concurrent requests for one key only the first runs it.
            var result = failure.Ran ? ForgeCmsMeters.Tags.Miss : ForgeCmsMeters.Tags.Hit;
            meters?.CacheRequest(result);
            return (page.Bytes, result);
        }
        catch (InvalidOperationException ex) when (RenderCacheability.UncacheableValue(ex) is byte[] temporary)
        {
            // Every request that waited for this render learns that it is temporary.
            RenderCacheability.Forbid();
            meters?.CacheRequest(ForgeCmsMeters.Tags.Bypass);
            return (temporary, ForgeCmsMeters.Tags.Bypass);
        }
        catch (Exception ex) when (ex.Data[RenderFailureKey] is true && !ct.IsCancellationRequested)
        {
            // The render ran on the request of a caller that left, so its failure may only be that of the disposed request.
            // The waiting requests share a new render.
            return await GetOrRenderCoreAsync(target, site, render, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ex.Data.Contains(RenderFailureKey) && ex is not OperationCanceledException)
        {
            LogCacheFailure(logger, ex);
            meters?.CacheRequest(ForgeCmsMeters.Tags.Error);
            return (await render(ct).ConfigureAwait(false), ForgeCmsMeters.Tags.Error);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The page cache failed; the page is rendered without it.")]
    private static partial void LogCacheFailure(ILogger logger, Exception exception);
}
