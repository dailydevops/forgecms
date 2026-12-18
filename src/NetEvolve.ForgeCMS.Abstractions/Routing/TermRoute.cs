namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// A term page: the published items that carry one tag or category. Its items are listed through
/// <see cref="IContentRouteIndex.GetTermItemsAsync"/>. A term page is never a draft; a term that only drafts carry has no page.
/// </summary>
/// <param name="Kind">The kind of the term.</param>
/// <param name="Slug">The address form of the term, the segment of the address.</param>
/// <param name="Title">The display name of the term.</param>
public sealed record TermRoute(TermKind Kind, string Slug, string Title) : RouteResolution
{
    /// <summary>
    /// Gets the tag of the language of the term page (<see cref="Configuration.SiteLanguage.Tag"/>; <c>/de/tags/&lt;slug&gt;/</c> lists
    /// German items only), or <see langword="null"/> when the site has no language list.
    /// </summary>
    public string? Language { get; init; }
}
