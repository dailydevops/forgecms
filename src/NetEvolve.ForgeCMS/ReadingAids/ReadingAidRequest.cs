namespace NetEvolve.ForgeCMS.ReadingAids;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Diagnostics;

/// <summary>What the aids of one page are computed from.</summary>
/// <param name="Item">The content item.</param>
/// <param name="RouteMetadata">The front matter of the route: the page's own values over the cascaded ones.</param>
/// <param name="Html">The rendered HTML of the body, before directives are expanded.</param>
/// <param name="IsPost">Whether the page is shown by the post layout (a page gets a table of contents only).</param>
/// <param name="IsPreview">Whether this is the preview of a draft (only the table of contents and the reading time).</param>
/// <param name="Collection">The collection of the item.</param>
/// <param name="CollectionName">The name of the collection.</param>
/// <param name="Language">The language of the page on a multilingual site, otherwise <see langword="null"/>.</param>
/// <param name="TagSlugs">The slugs of the first tags of the post that have a page.</param>
/// <param name="Warnings">The warnings of this render.</param>
internal sealed record ReadingAidRequest(
    ContentItem Item,
    IReadOnlyDictionary<string, object?> RouteMetadata,
    string Html,
    bool IsPost,
    bool IsPreview,
    CollectionDefinition? Collection,
    string CollectionName,
    string? Language,
    IReadOnlyList<string> TagSlugs,
    RenderWarnings? Warnings
);
