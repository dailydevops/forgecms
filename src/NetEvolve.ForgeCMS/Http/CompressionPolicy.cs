namespace NetEvolve.ForgeCMS.Http;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Net.Http.Headers;

/// <summary>
/// Decides whether a response may be compressed. Default is no: only the ForgeCMS page endpoint and static asset
/// endpoints qualify, so dynamic host and admin responses (antiforgery tokens next to attacker-influenced content, BREACH)
/// are never compressed, whatever their path. Nothing here reads a request header other than <c>Authorization</c>, and no
/// request value is logged or stored.
/// </summary>
internal static class CompressionPolicy
{
    internal static bool Allows(HttpContext context)
    {
        var response = context.Response;
        var metadata = context.GetEndpoint()?.Metadata;
        return metadata is not null
            && (
                metadata.GetMetadata<PageEndpointMarker>() is not null
                || metadata.GetMetadata<StaticAssetDescriptor>() is not null
            )
            && response.StatusCode == StatusCodes.Status200OK
            && !response.Headers.ContainsKey(HeaderNames.SetCookie)
            && !response.Headers.ContainsKey(HeaderNames.ContentEncoding)
            && !response.Headers.CacheControl.ToString().Contains("no-store", StringComparison.OrdinalIgnoreCase)
            && !context.Request.Headers.ContainsKey(HeaderNames.Authorization)
            && context.User.Identity?.IsAuthenticated != true;
    }
}
