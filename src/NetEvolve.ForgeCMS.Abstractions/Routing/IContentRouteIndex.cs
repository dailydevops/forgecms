namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Resolves a request path to content and the other way round: the address of a content item and the overview
/// address of a collection. The lookup rules (page, section overview, page-local asset, <c>{slug}</c> URLs,
/// cascade, <c>permalink</c>) live in the store that implements this contract; the core does not copy them.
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
/// Global assets below <c>/media</c> are not resolved here.
/// </para>
/// <para>
/// Addresses: every address this contract returns (<see cref="ContentAddress.Address"/>,
/// <see cref="RouteRedirect.Target"/>, <see cref="GetOverviewAddressAsync"/>) is a site-relative request path in
/// exactly the form <see cref="ResolveAsync"/> accepts: it starts with <c>/</c> and has no trailing slash (except
/// the root <c>/</c>), no query, no fragment, no host.
/// </para>
/// <para>
/// Permalinks: the front matter key <c>permalink</c> of a page (its own value; a value inherited through
/// <c>cascade</c> does not count) moves the page to that address. A valid permalink is a string of at most 2048
/// characters that starts with exactly one <c>/</c>, has no trailing slash (except the root), no empty segment, no
/// <c>.</c> or <c>..</c> segment, no <c>?</c>, <c>#</c> or backslash, no control, format or white-space character,
/// no percent-encoded sequence (<c>%</c> followed by two hex digits, any case; write the character itself) and does
/// not start with a reserved prefix (<c>/media</c>, <c>/_framework</c>, <c>/_content</c>, <c>/_blazor</c>, compared
/// per segment and case-insensitively). Because of these rules a permalink cannot name a host or a path outside the
/// site. An invalid permalink is ignored with a warning naming file and value; the page stays at its derived
/// address. For a page with a valid permalink, the permalink resolves to its <see cref="PageRoute"/> and the
/// address derived from the file path resolves to <see cref="RouteRedirect"/>. A permalink changes only the
/// address of the page; its page-local assets keep their derived addresses.
/// </para>
/// <para>
/// Permalink collisions: when a permalink is also the permalink of another page, or equals the address of another
/// page, a section overview or a page-local asset, that address resolves to <see cref="RouteNotFound"/> and none of
/// the files claiming it is served there (the same rule as for duplicate routes). One warning names every file. The
/// pages whose permalink collided are not moved: they stay at their derived addresses and the derived addresses do
/// not redirect. A draft keeps its flag and its permalink takes part in collision detection, so that publishing it
/// later cannot silently change another page. The collision check compares against the derived addresses, not
/// against the addresses other pages reach through their own permalinks.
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

    /// <summary>Gets the public address of a content item.</summary>
    /// <param name="path">The content path of the item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The address (the validated permalink when the page has one) and the draft flag, or <see langword="null"/>
    /// when the item has no route: an unknown path, a file that is not a page or is ignored, or a route that is
    /// not served because of a collision.
    /// </returns>
    ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct);

    /// <summary>Gets the overview address of a collection, the address of its root.</summary>
    /// <param name="collection">The name of the collection, compared ordinally and case-sensitively.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The address of the collection root, for example <c>/posts</c>, or <see langword="null"/> when no
    /// collection has that name. The address is that of the collection whether or not content is currently
    /// served there; for a <c>{path}</c> collection with a root <c>index.md</c> it is the address of that page.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct);
}
