namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// The search page. Created only from the validated query parameters, never from the raw request. Without a query and
/// without an error it is the empty form page; every other search page is never cached and never stored as a file.
/// </summary>
/// <param name="Query">The accepted query, or <see langword="null"/>.</param>
/// <param name="Error">Why the query was rejected, or <see langword="null"/>.</param>
/// <param name="Text">The normalized query to show again; empty when there is none that may be shown.</param>
internal sealed record SearchTarget(SearchQuery? Query, SearchQueryError? Error, string Text) : RenderTarget
{
    /// <summary>Gets a value indicating whether this is the empty form page, the only search page that is cached.</summary>
    /// <summary>Gets a value indicating whether the search is counted; the endpoint sets it for a GET only.</summary>
    internal bool Counted { get; init; }

    internal bool IsForm => Query is null && Error is null;
}
