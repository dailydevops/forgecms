namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// The request path is the other form of an address (a folder without its slash, a single file with one) or the
/// address derived from the file path of a page that has a valid <c>permalink</c>. The caller answers 301 to
/// <see cref="Target"/>, which is always the canonical address that is served, never another redirect.
/// </summary>
/// <param name="Target">
/// The canonical address that is served: a site-relative address in the form
/// <see cref="IContentRouteIndex.ResolveAsync"/> serves. It is validated by the index and can never name a host, a
/// query or a path outside the site.
/// </param>
/// <param name="IsDraft">
/// Whether the page is a draft. The caller answers the same 404 as for an unknown address unless it shows drafts,
/// so that neither the draft nor its permalink is revealed.
/// </param>
public sealed record RouteRedirect(string Target, bool IsDraft) : RouteResolution;
