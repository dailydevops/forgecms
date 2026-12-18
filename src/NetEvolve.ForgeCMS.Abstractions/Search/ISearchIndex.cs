namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Full-text index over published content. It holds only what the core gives it and never decides visibility: the core
/// offers a <see cref="SearchDocument"/> only for an item the route index serves publicly and that is not a draft, and
/// it removes the document as soon as that stops being true. Ranking: a document ranks higher the more of its title,
/// tags and body match; a title match outweighs a tag match, a tag match outweighs a body match; ties are ordered by
/// date (newest first, no date last), then by path (ordinal). Implementations are thread-safe.
/// </summary>
public interface ISearchIndex
{
    /// <summary>Searches the index.</summary>
    /// <param name="query">The validated query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One page of hits; never throws for a query without matches.</returns>
    ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken);

    /// <summary>Adds or replaces one document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken);

    /// <summary>Removes the document of a path; an unknown path is ignored.</summary>
    /// <param name="path">The content path.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken);

    /// <summary>Replaces the whole content (start, configuration change) and sets the state to <see cref="SearchIndexState.Ready"/>.</summary>
    /// <param name="documents">At most <see cref="SearchLimits.MaxDocuments"/> documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken);
}
