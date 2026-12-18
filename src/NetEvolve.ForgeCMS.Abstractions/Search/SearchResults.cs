namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the search page (form and results). Optional; without a component the search address answers 404.</summary>
[OptionalSlot]
public abstract class SearchResults : ForgeTemplate<SearchResultsModel>;
