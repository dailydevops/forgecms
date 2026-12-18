namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>A page whose content is shown directly. The body is read through <see cref="IContentStore"/>.</summary>
/// <param name="Path">The content path of the page.</param>
/// <param name="Id">The id of the page.</param>
/// <param name="Collection">The name of the collection.</param>
/// <param name="Metadata">The front matter of the page with the cascade of all section files above applied.</param>
/// <param name="IsDraft">Whether the page is a draft; the caller decides whether to serve it.</param>
/// <param name="Section">The nearest section file, or <see langword="null"/>.</param>
public sealed record PageRoute(
    ContentPath Path,
    ContentId Id,
    string Collection,
    IReadOnlyDictionary<string, object?> Metadata,
    bool IsDraft,
    RouteSection? Section
) : RouteResolution
{
    /// <summary>
    /// Gets the tag of the language of this page (<see cref="Configuration.SiteLanguage.Tag"/>), or <see langword="null"/>
    /// when the site has no language list. It is the language of the file; the index serves no fallback (the core does).
    /// </summary>
    public string? Language { get; init; }
}
