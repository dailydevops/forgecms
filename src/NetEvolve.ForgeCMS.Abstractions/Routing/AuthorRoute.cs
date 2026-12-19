namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The page of one author, see <see cref="AuthorAddresses.Author"/>. Following pages are not routes of the index.</summary>
/// <param name="Id">The author identifier as it appears in the address.</param>
/// <param name="Name">The display name of the author.</param>
public sealed record AuthorRoute(string Id, string Name) : RouteResolution
{
    /// <summary>Gets the tag of the language of the page, or <see langword="null"/> for a site with one language.</summary>
    public string? Language { get; init; }
}
