namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The overview of all terms of one kind (<c>/tags/</c> or <c>/categories/</c>). It is not paged. The terms are listed
/// through <see cref="IContentRouteIndex.GetTermsAsync"/>.
/// </summary>
/// <param name="Kind">The kind of the listed terms.</param>
public sealed record TermOverviewRoute(TermKind Kind) : RouteResolution
{
    /// <summary>Gets the tag of the language of the overview (<c>/de/tags/</c>), or <see langword="null"/> when the site has no language list.</summary>
    public string? Language { get; init; }
}
