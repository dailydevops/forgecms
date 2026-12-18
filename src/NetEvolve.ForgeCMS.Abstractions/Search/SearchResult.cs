namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>The answer of <see cref="ISearchIndex.SearchAsync"/>.</summary>
/// <param name="Hits">The hits of the requested page, best first.</param>
/// <param name="TotalCount">The number of matching documents over all pages, at most <see cref="SearchLimits.MaxCandidates"/>.</param>
/// <param name="State">Whether the answer is complete.</param>
public sealed record SearchResult(IReadOnlyList<SearchHit> Hits, int TotalCount, SearchIndexState State);
