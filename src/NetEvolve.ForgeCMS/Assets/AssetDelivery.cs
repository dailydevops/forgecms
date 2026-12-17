namespace NetEvolve.ForgeCMS.Assets;

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Streams an asset from the asset store: <c>ETag</c> and conditional requests, single byte ranges, cache headers,
/// <c>nosniff</c>, and an attachment for every type that is not on the inline allow-list. GET and HEAD are checked by the caller.
/// </summary>
internal sealed partial class AssetDelivery(
    IAssetStore store,
    IOptions<ForgeCmsOptions> options,
    ILogger<AssetDelivery> logger
)
{
    /// <summary>Delivers the asset; returns <see langword="false"/> (nothing written) when there is none to deliver.</summary>
    internal async Task<bool> DeliverAsync(
        HttpContext context,
        AssetPath path,
        CancellationToken ct,
        bool preview = false
    )
    {
        ct.ThrowIfCancellationRequested();
        AssetHandle? handle;
        try
        {
            handle = await store.GetAsync(path, ct).ConfigureAwait(false);
        }
        catch (InvalidAssetPathException)
        {
            LogRejectedPath(logger, LogText.Clean(path.Value));
            return false;
        }

        if (handle is null)
        {
            return false;
        }

        var inline = AssetContentTypes.TryGetInline(handle.Info.ContentType, out var mediaType);
        if (!inline)
        {
            LogNotInline(logger, LogText.Clean(path.Value), LogText.Clean(handle.Info.ContentType));
        }

        var response = context.Response;
        var maxAge = (long)Math.Max(0, options.Value.AssetCacheMaxAge.TotalSeconds);
        response.Headers.CacheControl = preview ? "no-store, private" : $"public, max-age={maxAge}, must-revalidate";
        response.Headers.XContentTypeOptions = "nosniff";
        // A preview carries no validators: no ETag, no Last-Modified, so no conditional answer.
        var etag = preview
            ? null
            : new EntityTagHeaderValue(
                $"\"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(handle.Info.Version.Value)).AsSpan(0, 16))}\""
            );
        // Only the unit "bytes" is defined; the framework would apply a range of any other unit to the bytes.
        if (
            context.Request.Headers.Range.Count > 0
            && !context.Request.Headers.Range.ToString().StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)
        )
        {
            _ = context.Request.Headers.Remove(HeaderNames.Range);
        }

        var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
        await Results
            .Stream(
                stream,
                mediaType,
                inline ? null : FileName(path),
                preview ? null : handle.Info.LastModified,
                etag,
                enableRangeProcessing: true
            )
            .ExecuteAsync(context)
            .ConfigureAwait(false);
        return true;
    }

    // Only a plain name reaches the header; the framework encodes it (RFC 6266 / 5987) on top of this.
    private static string FileName(AssetPath path)
    {
        var name = path.Value[(path.Value.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        return string.Create(name.Length, name, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = char.IsControl(c) || c is '"' or '\\' or ';' or '/' or '%' or '\u2028' or '\u2029' ? '_' : c;
            }
        });
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The asset store rejected the asset path '{Path}'; answering 404."
    )]
    private static partial void LogRejectedPath(ILogger logger, string path);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The asset '{Path}' has the stored media type '{ContentType}', which is not served inline; sending it as a download."
    )]
    private static partial void LogNotInline(ILogger logger, string path, string contentType);
}
