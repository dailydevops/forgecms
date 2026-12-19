namespace NetEvolve.ForgeCMS.Search;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;

internal sealed class InvertedSearchIndex : ISearchIndex
{
    public ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    public ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    public ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken) =>
        throw new NotImplementedException();

    public ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
