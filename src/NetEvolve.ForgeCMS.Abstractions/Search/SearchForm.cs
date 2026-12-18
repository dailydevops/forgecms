namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the search form (a GET form to <see cref="SearchFormModel.Action"/>). Optional; a theme places it in the header or the sidebar.</summary>
[OptionalSlot]
public abstract class SearchForm : ForgeTemplate<SearchFormModel>;
