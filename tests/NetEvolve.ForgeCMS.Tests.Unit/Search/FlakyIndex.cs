namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Delegates to a real index and can fail or block <c>ReplaceAllAsync</c>.</summary>
internal sealed class FlakyIndex(ISearchIndex inner) : ISearchIndex
{
    internal int ReplaceCalls { get; private set; }

    internal int FailNext { get; set; }

    // When set, ReplaceAllAsync waits for a release (and for the token) before it changes the index.
    internal SemaphoreSlim? Gate { get; set; }

    public ValueTask<SearchResult> SearchAsync(SearchQuery query, CancellationToken cancellationToken) =>
        inner.SearchAsync(query, cancellationToken);

    public ValueTask UpsertAsync(SearchDocument document, CancellationToken cancellationToken) =>
        inner.UpsertAsync(document, cancellationToken);

    public ValueTask RemoveAsync(ContentPath path, CancellationToken cancellationToken) =>
        inner.RemoveAsync(path, cancellationToken);

    public async ValueTask ReplaceAllAsync(IReadOnlyList<SearchDocument> documents, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReplaceCalls++;
        if (Gate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        if (FailNext > 0)
        {
            FailNext--;
            throw new InvalidOperationException("index failed");
        }

        await inner.ReplaceAllAsync(documents, cancellationToken);
    }
}
