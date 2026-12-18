namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One result. The address is not part of it: the core resolves it from the route index when it renders.</summary>
/// <param name="Path">The content path.</param>
/// <param name="Title">The title as indexed (plain text).</param>
/// <param name="Snippet">
/// The snippet: an excerpt of the body as plain-text parts, never markup. Joined, the parts are one contiguous piece of the
/// indexed body (original case and spelling, no ellipsis added) of at most <see cref="SearchLimits.MaxSnippetLength"/>
/// characters that contains the first matching body word, a surrogate pair is never split. Every part is non-empty;
/// a part with <see cref="SearchSnippetPart.IsMatch"/> is a body word that starts with a query term (or the part of it
/// inside the excerpt). The list is empty when no body word matches (the document matched in title or tags only).
/// </param>
/// <param name="Date">The publication date, or <see langword="null"/>.</param>
public sealed record SearchHit(
    ContentPath Path,
    string Title,
    IReadOnlyList<SearchSnippetPart> Snippet,
    DateTimeOffset? Date
);
