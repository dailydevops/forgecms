namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// Resolves a request path to content. The lookup rules (page, section overview, page-local asset, <c>{slug}</c>
/// URLs, cascade) live in the store that implements this contract; the core does not copy them.
/// </summary>
/// <remarks>
/// <para>
/// Request path: the already percent-decoded path as in <c>HttpRequest.Path</c>. It starts with <c>/</c>, has no
/// trailing slash (except the root <c>/</c>) and no query or fragment. The index does not normalize anything:
/// the string is compared ordinally and case-sensitively against the routes it serves. Every string that is not
/// exactly such a route resolves to <see cref="RouteNotFound"/> without an exception. This includes empty
/// strings, a missing leading slash, a trailing slash, empty segments, <c>.</c> and <c>..</c> segments,
/// backslashes, encoded sequences (they are literal characters), control characters and very long input.
/// Redirecting <c>/about/</c> to <c>/about</c> is the job of the caller.
/// </para>
/// <para>
/// An implementation never derives a file system or database access from the raw string; it only looks the
/// string up in what it has indexed.
/// </para>
/// <para>
/// Route collisions: when more than one file claims a route (the same slug inside a <c>{slug}</c> collection,
/// or two collections producing the same route), the route resolves to <see cref="RouteNotFound"/> and none of
/// the files is served. The implementation reports the collision as a warning and keeps serving everything else.
/// </para>
/// <para>
/// <c>permalink</c> is not evaluated here, and global assets below <c>/media</c> are not resolved here.
/// </para>
/// </remarks>
public interface IContentRouteIndex
{
    /// <summary>Resolves a request path.</summary>
    /// <param name="requestPath">The request path, see the remarks of <see cref="IContentRouteIndex"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What serves the path, or <see cref="RouteNotFound"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="requestPath"/> is <see langword="null"/>.</exception>
    ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct);
}
