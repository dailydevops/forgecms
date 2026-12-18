namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The overview of all authors, see <see cref="AuthorAddresses.Overview"/>; served only when at least one author page is.</summary>
public sealed record AuthorOverviewRoute : RouteResolution
{
    /// <summary>Gets the tag of the language of the page, or <see langword="null"/> for a site with one language.</summary>
    public string? Language { get; init; }
}
