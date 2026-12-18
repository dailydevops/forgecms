namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>An alias address that redirects to a page, see <see cref="IContentRouteIndex.GetAliasesAsync"/>.</summary>
/// <param name="Alias">
/// The alias address without a trailing slash (<c>/old</c>; <c>/old/</c> is the same alias). It is validated by the
/// index with the permalink rules, so it can be written as a file name below the site root.
/// </param>
/// <param name="Target">The canonical address of the page that declares the alias, the target of the redirect.</param>
/// <param name="IsDraft">
/// Whether the page is a draft. A draft alias behaves like the draft itself; a static export does not write it.
/// </param>
public sealed record AliasRoute(string Alias, string Target, bool IsDraft);
