namespace NetEvolve.ForgeCMS.Search;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Builds the models of the search page: the form that every page carries and the results of a search. Every hit is
/// checked against the route index again; what is not public any more is not shown. The query is only ever shown in its
/// normalized form (the model is encoded by the theme), never logged and never part of a cache key.
/// </summary>
internal sealed class SearchPage(
    SearchSettings settings,
    ISearchIndex search,
    IContentRouteIndex routes,
    ISiteConfigurationProvider configuration,
    PageViewRecorder views,
    DocumentRegistry? documents = null
)
{
    /// <summary>
    /// Gets the model of the search form, or <see langword="null"/> when the search is off, has no results component or is
    /// hidden by content at its address.
    /// </summary>
    internal async ValueTask<SearchFormModel?> FormAsync(string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return
            !settings.IsAvailable
            || await SearchShadows.FindAsync(settings, documents, routes, ct).ConfigureAwait(false) is not null
            ? null
            : new SearchFormModel(settings.Address, query);
    }

    internal async ValueTask<SearchResultsModel> ResultsAsync(SearchTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (target.IsForm)
        {
            return new SearchResultsModel(string.Empty, SearchQueryError.Empty, SearchIndexState.Ready, [], 0, 1, 0);
        }

        if (target.Query is not { } query)
        {
            return new SearchResultsModel(target.Text, target.Error, SearchIndexState.Ready, [], 0, 1, 0);
        }

        var result = await search.SearchAsync(query, ct).ConfigureAwait(false);
        if (target.Counted && query.Page == 1)
        {
            // Only the first result page of a GET counts; a search answered while the index builds is never "without results".
            views.RecordSearch(result.TotalCount == 0 && result.State == SearchIndexState.Ready);
        }

        var site = configuration.Current;
        var start = await SearchDocumentFactory.StartPageAsync(routes, ct).ConfigureAwait(false);
        var items = new List<SearchResultItem>(result.Hits.Count);
        foreach (var hit in result.Hits)
        {
            if (
                await SearchDocumentFactory.IsPublicAsync(site, routes, hit.Path, start, ct).ConfigureAwait(false)
                && await routes.GetAddressAsync(hit.Path, ct).ConfigureAwait(false) is { IsDraft: false } address
            )
            {
                items.Add(
                    new SearchResultItem(
                        new Uri(AddressEncoder.Path(address.Address), UriKind.Relative),
                        hit.Title,
                        hit.Snippet,
                        hit.Date
                    )
                );
            }
        }

        var pageCount = (result.TotalCount + SearchRequestParser.PageSize - 1) / SearchRequestParser.PageSize;
        var previous = query.Page > 1 ? Math.Max(1, Math.Min(query.Page - 1, pageCount)) : 0;
        return new SearchResultsModel(
            target.Text,
            null,
            result.State,
            items,
            result.TotalCount,
            query.Page,
            pageCount,
            previous > 0 ? PageUrl(target.Text, previous) : null,
            query.Page < pageCount ? PageUrl(target.Text, query.Page + 1) : null
        );
    }

    private Uri PageUrl(string text, int page) =>
        new(
            $"{settings.Address}?{SearchRequestParser.QueryParameter}={Uri.EscapeDataString(text)}"
                + (page > 1 ? $"&{SearchRequestParser.PageParameter}={page}" : string.Empty),
            UriKind.Relative
        );
}
