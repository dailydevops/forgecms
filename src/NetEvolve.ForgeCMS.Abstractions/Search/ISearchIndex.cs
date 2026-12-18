namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Full-text index over published content. The core fills it (push): it decides visibility, extracts the plain text and
/// hands over finished <see cref="SearchDocument"/> values. An index never receives a draft, front matter or Markdown,
/// never decides what is public and never reads content itself. Implementations are thread-safe.
/// <para>
/// <b>Words.</b> A word is a maximal run of letters and digits of the text, together with the combining marks that follow
/// them. Everything else (whitespace, punctuation, symbols) only separates words. Words are compared in Unicode form KC,
/// upper-cased with the invariant culture, ordinally. The same rules normalize a query (see <see cref="SearchQuery"/>).
/// </para>
/// <para>
/// <b>Matching.</b> A document matches a query when every term of the query is the prefix of at least one word of the
/// title, the tags (word by word) or the body. There are no operators, phrases or wildcards.
/// </para>
/// <para>
/// <b>Ranking.</b> The score of a document is the sum over all terms of the weights of the fields in which the term
/// matches: title 4, tag 2, body 1. A field counts once per term however often the term occurs in it. Hits are ordered
/// by score (highest first), then by date (newest first, compared as instants; documents without a date last), then by
/// path (ordinal comparison, case-sensitive).
/// </para>
/// <para>
/// <b>Limits.</b> At most <see cref="SearchLimits.MaxDocuments"/> documents are held; a document with a new path beyond
/// that is ignored, the replacement of an existing path never is. Per document the title is cut at
/// <see cref="SearchLimits.MaxTitleLength"/> characters, the body at <see cref="SearchLimits.MaxBodyLength"/>
/// characters and each tag at <see cref="SearchLimits.MaxTagLength"/> characters (a surrogate pair is never split),
/// and only the first <see cref="SearchLimits.MaxTags"/> tags are used. A query scores at most <see cref="SearchLimits.MaxCandidates"/>
/// matching documents: the first ones in ascending ordinal path order; the others are neither scored nor counted.
/// The core logs the warnings about dropped documents or truncated text; the index does not.
/// </para>
/// <para>
/// <b>State.</b> A new index is <see cref="SearchIndexState.Building"/> until <see cref="ReplaceAllAsync"/> has completed
/// for the first time; it answers (with what it holds) in every state.
/// </para>
/// <para>
/// <b>Cancellation.</b> Every method throws <see cref="OperationCanceledException"/> for a token that is cancelled; a
/// cancelled call changes nothing.
/// </para>
/// </summary>
public interface ISearchIndex
{
    /// <summary>Searches the index.</summary>
    /// <param name="query">The validated query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// One page of hits in rank order and the number of matching documents over all pages (at most
    /// <see cref="SearchLimits.MaxCandidates"/>). Never throws for a query without matches: the page is empty.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
    ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken);

    /// <summary>Adds one document, or replaces the document with the same path completely (all fields and the date).</summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken);

    /// <summary>Removes the document of a path; an unknown path is ignored. Paths are compared ordinally.</summary>
    /// <param name="path">The content path.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the whole content (start, configuration change) and sets the state to <see cref="SearchIndexState.Ready"/>.
    /// The list is not kept. For two documents with the same path the later one wins; beyond
    /// <see cref="SearchLimits.MaxDocuments"/> distinct paths the later documents are ignored.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="documents"/> is <see langword="null"/>.</exception>
    ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken);
}
