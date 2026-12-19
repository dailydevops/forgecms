namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the search page (heading, state, hits and paging; no form, the one form is the <see cref="SearchForm"/> slot). Optional; without a component the search address answers 404.</summary>
[OptionalSlot]
public abstract class SearchResults : ForgeTemplate<SearchResultsModel>;
