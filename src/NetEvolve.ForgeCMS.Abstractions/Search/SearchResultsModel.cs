namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="SearchResults"/>. Every string is plain text; the component encodes it (Razor does).</summary>
/// <param name="Query">The normalized query text (<see cref="SearchQuery.Text"/>), or empty when none was asked or it was rejected.</param>
/// <param name="Error">Why the text was rejected, or <see langword="null"/>.</param>
/// <param name="State">Whether the index is complete.</param>
/// <param name="Results">The results of the current page.</param>
/// <param name="TotalCount">The number of results over all pages.</param>
/// <param name="Page">The current page, starting at 1.</param>
/// <param name="PageCount">The number of pages; 0 without results.</param>
/// <param name="PreviousPageUrl">The address of the previous page, or <see langword="null"/>; routing fills it.</param>
/// <param name="NextPageUrl">The address of the next page, or <see langword="null"/>; routing fills it.</param>
public sealed record SearchResultsModel(
    string Query,
    SearchQueryError? Error,
    SearchIndexState State,
    IReadOnlyList<SearchResultItem> Results,
    int TotalCount,
    int Page,
    int PageCount,
    Uri? PreviousPageUrl = null,
    Uri? NextPageUrl = null
) : ForgeModel;
