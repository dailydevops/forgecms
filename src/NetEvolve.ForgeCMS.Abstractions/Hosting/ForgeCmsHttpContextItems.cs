namespace NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Keys ForgeCMS components use in <c>HttpContext.Items</c> to tell each other what already happened for the current request.</summary>
/// <remarks>
/// <c>HttpContext.Items</c> is server-side state of one request. A client cannot set an entry through a request header, a cookie or a query string,
/// so a reader may trust the keys below as long as no component of the host writes them.
/// </remarks>
public static class ForgeCmsHttpContextItems
{
    /// <summary>
    /// The key the ForgeCMS security-headers middleware (<c>UseForgeCmsSecurityHeaders()</c>) sets, with the value <see langword="true"/>, for every request it handles.
    /// It sets the key before it calls the next middleware, so a component later in the pipeline can read it while it prepares its response.
    /// </summary>
    /// <remarks>
    /// A reader may conclude that the middleware is part of the pipeline and sets the ForgeCMS security headers when the response starts,
    /// unless a header is already present. A missing key means the middleware did not see the request. Components other than the
    /// middleware must not set the key.
    /// </remarks>
    public const string SecurityHeadersApplied = "NetEvolve.ForgeCMS.SecurityHeadersApplied";
}
