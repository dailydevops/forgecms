namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One result. The address is not part of it: the core resolves it from the route index when it renders.</summary>
/// <param name="Path">The content path.</param>
/// <param name="Title">The title as indexed (plain text).</param>
/// <param name="Snippet">The snippet, at most <see cref="SearchLimits.MaxSnippetLength"/> characters of text; empty when only the title matched.</param>
/// <param name="Date">The publication date, or <see langword="null"/>.</param>
public sealed record SearchHit(
    ContentPath Path,
    string Title,
    IReadOnlyList<SearchSnippetPart> Snippet,
    DateTimeOffset? Date
);
