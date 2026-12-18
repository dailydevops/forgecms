namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>One result of the page.</summary>
/// <param name="Url">The address of the page, from the route index.</param>
/// <param name="Title">The title.</param>
/// <param name="Snippet">The snippet pieces, see <see cref="SearchSnippetPart"/>.</param>
/// <param name="Date">The publication date, or <see langword="null"/>.</param>
public sealed record SearchResultItem(
    Uri Url,
    string Title,
    IReadOnlyList<SearchSnippetPart> Snippet,
    DateTimeOffset? Date
);
