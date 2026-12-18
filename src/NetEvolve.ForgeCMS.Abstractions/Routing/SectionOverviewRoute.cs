namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// A section overview. Its items are listed through <see cref="IContentStore.QueryAsync"/> with
/// <see cref="ContentQuery.Folder"/> set to <see cref="Folder"/>. Overviews never list drafts and are never drafts.
/// </summary>
/// <param name="Collection">The name of the collection.</param>
/// <param name="Folder">
/// The folder of the overview. For a <c>{slug}</c> collection this is always the collection folder.
/// </param>
/// <param name="Title">The title from the section file, or a default title.</param>
/// <param name="Section">The section file, or <see langword="null"/> for an automatic overview.</param>
public sealed record SectionOverviewRoute(string Collection, ContentPath Folder, string Title, RouteSection? Section)
    : RouteResolution
{
    /// <summary>
    /// Gets the tag of the language of this overview (<see cref="Configuration.SiteLanguage.Tag"/>), or <see langword="null"/>
    /// when the site has no language list. It is the language of the file, also for a fallback served by the core.
    /// </summary>
    public string? Language { get; init; }
}
