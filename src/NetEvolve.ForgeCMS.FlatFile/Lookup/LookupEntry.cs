namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One row of the route table.</summary>
/// <param name="Route">The canonical route (URL path) without trailing slash (the root is <c>/</c>).</param>
/// <param name="Kind">The kind of entry.</param>
/// <param name="Path">
/// The source path relative to the content root. For an automatic overview without <c>_index.md</c> it is the folder.
/// </param>
/// <param name="Title">The title from front matter, or a default title.</param>
/// <param name="IsDraft">Whether the page is a draft.</param>
/// <param name="Metadata">The front matter with the cascade of all <c>_index.md</c> above applied.</param>
/// <param name="Section">The nearest <c>_index.md</c>, or <see langword="null"/>.</param>
/// <param name="Permalink">
/// The valid <c>permalink</c> of a page from its own front matter, or <see langword="null"/>. Whether the page is
/// moved depends on collisions, which only the route index can see.
/// </param>
/// <param name="Aliases">
/// The valid <c>aliases</c> of a page from its own front matter, normalized (no trailing slash), without duplicates;
/// empty for every other entry. Collisions are decided by the route index.
/// </param>
/// <param name="PublishAt">
/// The valid <c>publishAt</c> of a page from its own front matter when the page is not a draft, or
/// <see langword="null"/>. <see cref="IsDraft"/> is set while this instant lies after the evaluated instant.
/// </param>
public sealed record LookupEntry(
    string Route,
    LookupEntryKind Kind,
    ContentPath Path,
    string Title,
    bool IsDraft,
    IReadOnlyDictionary<string, object?> Metadata,
    LookupSection? Section,
    string? Permalink = null,
    IReadOnlyList<string>? Aliases = null,
    DateTimeOffset? PublishAt = null
);
