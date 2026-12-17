namespace NetEvolve.ForgeCMS.Http;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;

/// <summary>The framework provider, restricted by <see cref="CompressionPolicy"/>.</summary>
internal sealed class ForgeCmsCompressionProvider(ResponseCompressionProvider inner) : IResponseCompressionProvider
{
    public ICompressionProvider? GetCompressionProvider(HttpContext context) => inner.GetCompressionProvider(context);

    public bool CheckRequestAcceptsCompression(HttpContext context) => inner.CheckRequestAcceptsCompression(context);

    // The framework asks this once per response, before the first byte is written and only for responses it is about to
    // compress. A compressed body is another representation than the one the strong ETag names, so the ETag becomes weak here.
    public bool ShouldCompressResponse(HttpContext context)
    {
        if (
            !CompressionPolicy.Allows(context)
            || !inner.ShouldCompressResponse(context)
            || inner.GetCompressionProvider(context) is null
        )
        {
            return false;
        }

        var etag = context.Response.Headers.ETag.ToString();
        if (etag.Length > 0 && etag[0] == '"')
        {
            context.Response.Headers.ETag = "W/" + etag;
        }

        return true;
    }
}
