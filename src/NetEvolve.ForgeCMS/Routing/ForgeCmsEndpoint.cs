namespace NetEvolve.ForgeCMS.Routing;

using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.StaticOnDemand;

/// <summary>The public request path: resolves, renders through the cache and writes the response.</summary>
internal sealed partial class ForgeCmsEndpoint(
    RouteResolver resolver,
    IPageRenderer renderer,
    PageCache cache,
    StaticPageLayer files,
    PageViewRecorder views,
    ISiteConfigurationProvider configuration,
    IOptions<ForgeCmsOptions> options,
    DynamicSlotFiller dynamicSlots,
    ILogger<ForgeCmsEndpoint> logger
)
{
    private const string HtmlType = "text/html; charset=utf-8";
    private const string NoStore = "no-store";
    private const string PreviewNoStore = "no-store, private";
    private const string RobotsHeader = "X-Robots-Tag";
    private const string RobotsValue = "noindex, nofollow";

    internal async Task HandleAsync(HttpContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var request = context.Request;
        var response = context.Response;
        var isHead = HttpMethods.IsHead(request.Method);
        if (!isHead && !HttpMethods.IsGet(request.Method))
        {
            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            response.Headers.Allow = "GET, HEAD";
            response.Headers.CacheControl = NoStore;
            return;
        }

        var path = request.Path.Value ?? "/";
        try
        {
            if (AssetAddresses.IsMedia(path))
            {
                if (
                    !AssetAddresses.TryParse(path, out var media)
                    || !await context
                        .RequestServices.GetRequiredService<AssetDelivery>()
                        .DeliverAsync(context, media, ct)
                        .ConfigureAwait(false)
                )
                {
                    Bare404(response);
                }

                return;
            }

            await DecideAsync(
                    context,
                    await resolver.ResolveAsync(path, request.Query, ct).ConfigureAwait(false),
                    path,
                    isHead,
                    ct
                )
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            LogRenderFailure(logger, ex, LogText.Clean(path));
            if (!response.HasStarted)
            {
                response.Clear();
                response.StatusCode = StatusCodes.Status500InternalServerError;
                response.Headers.CacheControl = NoStore;
            }
        }
    }

    private async Task DecideAsync(
        HttpContext context,
        RouteDecision decision,
        string path,
        bool isHead,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var response = context.Response;
        switch (decision)
        {
            case Moved moved:
                response.StatusCode = StatusCodes.Status301MovedPermanently;
                response.Headers.Location = moved.Location;
                break;
            case Serve serve:
                await ServeAsync(context, serve.Target, path, isHead, ct).ConfigureAwait(false);
                break;
            case ServeAsset file:
                if (
                    !await context
                        .RequestServices.GetRequiredService<AssetDelivery>()
                        .DeliverAsync(context, file.Path, ct)
                        .ConfigureAwait(false)
                )
                {
                    await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                }

                break;
            case Draft draft:
                // Asked only now, after the index reported a draft: published and unknown addresses never reach the authorizer.
                if (
                    await context
                        .RequestServices.GetRequiredService<PreviewGate>()
                        .MayPreviewAsync(context, draft, ct)
                        .ConfigureAwait(false)
                )
                {
                    await PreviewAsync(context, draft.Inner, path, isHead, ct).ConfigureAwait(false);
                }
                else if (draft.Otherwise is { } otherwise)
                {
                    // What the public gets instead: the fallback page or file, or a redirect (never a draft again).
                    await DecideAsync(context, otherwise, path, isHead, ct).ConfigureAwait(false);
                }
                else
                {
                    await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                }

                break;
            case Missing:
                await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                break;
            default:
                Bare404(response);
                break;
        }
    }

    private async Task ServeAsync(
        HttpContext context,
        RenderTarget target,
        string path,
        bool isHead,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (target is SearchTarget search)
        {
            context.Response.Headers[RobotsHeader] = RobotsValue;
            // A result or rejection page is rendered for this one request: no cache, no file, no validators.
            if (!search.IsForm)
            {
                await SearchAsync(context.Response, search, isHead, ct).ConfigureAwait(false);
                return;
            }
        }

        ReadOnlyMemory<byte> body;
        var isDynamic = false;
        var isTemporary = false;
        try
        {
            (body, isTemporary) = await RenderCacheability
                .TrackAsync(() =>
                    cache.GetOrRenderAsync(
                        target,
                        configuration.Current,
                        c => files.ReadOrRenderAsync(context, target, k => renderer.RenderAsync(target, k), c),
                        ct
                    )
                )
                .ConfigureAwait(false);
            // The cached bytes stay as they are; a dynamic slot is rendered for this request, so the validator follows the filled body.
            isDynamic = DynamicSlotFiller.NeedsFill(body.Span);
            if (isDynamic)
            {
                body = await dynamicSlots.FillAsync(target, body.ToArray(), ct).ConfigureAwait(false);
            }
        }
        catch (ContentNotFoundException)
        {
            await NotFoundAsync(context.Response, path, isHead, ct).ConfigureAwait(false);
            return;
        }

        var response = context.Response;
        var etag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(body.Span).AsSpan(0, 16))}\"");
        var maxAge = (long)Math.Max(0, options.Value.ClientCacheMaxAge.TotalSeconds);
        response.Headers.CacheControl =
            isDynamic || isTemporary ? "private, no-cache" : $"public, max-age={maxAge}, must-revalidate";
        response.Headers.ETag = etag.ToString();
        if (
            new RequestHeaders(context.Request.Headers).IfNoneMatch is { Count: > 0 } candidates
            && candidates.Any(c => c.Equals(EntityTagHeaderValue.Any) || c.Compare(etag, useStrongComparison: false))
        )
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            Count(context, target, isHead);
            return;
        }

        var contentType = target is DocumentTarget document ? document.Document.ContentType.Header() : HtmlType;
        await WriteHtmlAsync(response, StatusCodes.Status200OK, body, isHead, ct, contentType).ConfigureAwait(false);
        Count(context, target, isHead);
    }

    // A view counts after the answer (200, or 304 once its status is set) was written; only for a GET, and only for a target
    // the resolver gave an address (pages, term and author pages, overviews). Never throws into the request.
    private void Count(HttpContext context, RenderTarget target, bool isHead)
    {
        // The page that answers an invalid form POST is rendered again for the visitor, it is no view of its own.
        if (!isHead && !context.Items.ContainsKey(FormSubmissionState.NotCounted))
        {
            views.Record(target.ViewAddress);
        }
    }

    private async Task SearchAsync(HttpResponse response, SearchTarget target, bool isHead, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = await FilledAsync(target with { Counted = !isHead }, target with { Counted = false }, ct)
            .ConfigureAwait(false);
        response.Headers.CacheControl = NoStore;
        await WriteHtmlAsync(response, StatusCodes.Status200OK, body, isHead, ct).ConfigureAwait(false);
    }

    // A permitted request sees a draft: never read from or written to the page cache, no validators, no 304.
    private async Task PreviewAsync(
        HttpContext context,
        RouteDecision decision,
        string path,
        bool isHead,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var response = context.Response;
        switch (decision)
        {
            case Moved moved:
                response.StatusCode = StatusCodes.Status301MovedPermanently;
                response.Headers.Location = moved.Location;
                response.Headers.CacheControl = PreviewNoStore;
                break;
            case Serve { Target: var target }:
                byte[] body;
                try
                {
                    body = await FilledAsync(target, target, ct).ConfigureAwait(false);
                }
                catch (ContentNotFoundException)
                {
                    await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                    return;
                }

                response.Headers.CacheControl = PreviewNoStore;
                await WriteHtmlAsync(response, StatusCodes.Status200OK, body, isHead, ct).ConfigureAwait(false);
                break;
            case ServeAsset file:
                if (
                    !await context
                        .RequestServices.GetRequiredService<AssetDelivery>()
                        .DeliverAsync(context, file.Path, ct, preview: true)
                        .ConfigureAwait(false)
                )
                {
                    await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                }

                break;
            default:
                await NotFoundAsync(response, path, isHead, ct).ConfigureAwait(false);
                break;
        }
    }

    private async Task NotFoundAsync(HttpResponse response, string path, bool isHead, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var notFound = new NotFoundTarget(path);
        var body = await FilledAsync(notFound, notFound, ct).ConfigureAwait(false);
        response.Headers.CacheControl = NoStore;
        await WriteHtmlAsync(response, StatusCodes.Status404NotFound, body, isHead, ct).ConfigureAwait(false);
    }

    // A page that is not cached is rendered with placeholders as well; it is filled before it is written.
    // The fill never counts a search again: only the render does.
    private async ValueTask<byte[]> FilledAsync(RenderTarget target, RenderTarget fillTarget, CancellationToken ct) =>
        await dynamicSlots
            .FillAsync(fillTarget, await renderer.RenderAsync(target, ct).ConfigureAwait(false), ct)
            .ConfigureAwait(false);

    private static void Bare404(HttpResponse response)
    {
        response.StatusCode = StatusCodes.Status404NotFound;
        response.Headers.CacheControl = NoStore;
    }

    private static async Task WriteHtmlAsync(
        HttpResponse response,
        int status,
        ReadOnlyMemory<byte> body,
        bool isHead,
        CancellationToken ct,
        string contentType = HtmlType
    )
    {
        ct.ThrowIfCancellationRequested();
        response.StatusCode = status;
        response.ContentType = contentType;
        response.ContentLength = body.Length;
        if (!isHead)
        {
            await response.Body.WriteAsync(body, ct).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Rendering '{Path}' failed; answering 500.")]
    private static partial void LogRenderFailure(ILogger logger, Exception exception, string path);
}
