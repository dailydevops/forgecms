namespace NetEvolve.ForgeCMS.StaticOnDemand;

using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Telemetry;

/// <summary>
/// The second cache level below the page cache: on a memory miss it reads the stored page, otherwise renders and stores it.
/// A request that is signed in, a response that already carries a cookie, a draft, a preview and everything that is not a
/// public page or overview is never read from or written to files.
/// </summary>
internal sealed class StaticPageLayer(
    StaticPageStore store,
    IContentRouteIndex index,
    ReservedPathPolicy reserved,
    ForgeCmsMeters? meters = null,
    ForgeCmsActivities? activities = null
)
{
    private const string ContentArea = "c";

    // Every request has a span; the render runs inside it. The result is the attribute.
    internal async ValueTask<byte[]> ReadOrRenderAsync(
        HttpContext context,
        RenderTarget target,
        Func<CancellationToken, ValueTask<byte[]>> render,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var activity = activities?.Start(ForgeCmsActivities.Spans.StaticRequest);
        try
        {
            var (body, result) = await ReadOrRenderCoreAsync(context, target, render, ct).ConfigureAwait(false);
            activities?.Stop(activity, result: result);
            return body;
        }
        catch (Exception ex)
        {
            // A failure ends the span as an error; a cancellation does not.
            activities?.Stop(activity, error: ex is not OperationCanceledException);
            throw;
        }
    }

    private async ValueTask<(byte[] Body, string Result)> ReadOrRenderCoreAsync(
        HttpContext context,
        RenderTarget target,
        Func<CancellationToken, ValueTask<byte[]>> render,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (
            !store.IsActive
            || context.User.Identities.Any(i => i.IsAuthenticated)
            || context.Response.Headers.ContainsKey("Set-Cookie")
            || PageCacheKeys.KeyOf(target) is null
            || await LocateAsync(target, ct).ConfigureAwait(false) is not var (area, address)
        )
        {
            meters?.StaticRequest(ForgeCmsMeters.Tags.Bypass);
            return (await render(ct).ConfigureAwait(false), ForgeCmsMeters.Tags.Bypass);
        }

        var generation = store.Generation;
        if (await store.TryReadAsync(area, address, ct).ConfigureAwait(false) is { } stored)
        {
            meters?.StaticRequest(ForgeCmsMeters.Tags.Hit);
            return (stored, ForgeCmsMeters.Tags.Hit);
        }

        var body = await render(ct).ConfigureAwait(false);
        // A cookie set while rendering means the answer is not for everyone.
        string result;
        // A page with a placeholder is not a file: a web server would deliver the placeholder.
        if (!context.Response.Headers.ContainsKey("Set-Cookie") && !DynamicSlotMarker.IsPresent(body))
        {
            await store.TryWriteAsync(area, address, body, generation, ct).ConfigureAwait(false);
            result = ForgeCmsMeters.Tags.Miss;
        }
        else
        {
            result = ForgeCmsMeters.Tags.Bypass;
        }

        meters?.StaticRequest(result);
        return (body, result);
    }

    // The place of a page comes from the address the index confirms for the route, never from the request path.
    private async ValueTask<(string Area, string Address)?> LocateAsync(RenderTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string area;
        string address;
        switch (target)
        {
            case ContentTarget { IsPreview: false } content:
                if (
                    await index.GetAddressAsync(content.Route.Path, ct).ConfigureAwait(false)
                    is not { IsDraft: false } confirmed
                )
                {
                    return null;
                }

                // A fallback page lives at the prefixed address, never at the address of the default page it shows.
                (area, address) = (
                    ContentArea,
                    content is { IsFallback: true, Language: { } language }
                        ? LanguageAddresses.Prefixed(language, confirmed.Address)
                        : confirmed.Address
                );
                break;
            case OverviewTarget overview:
                (area, address) = (
                    Path.Combine("o", overview.Page.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    overview.Address
                );
                break;
            default:
                return null;
        }

        var folder = address.Length > 1 && address[^1] == '/' ? address[..^1] : address;
        return reserved.IsReserved(address) || OutputPaths.Segments(folder) is null ? null : (area, address);
    }
}
