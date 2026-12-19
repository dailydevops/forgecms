namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Slot: the search form (a GET form to <see cref="SearchFormModel.Action"/>). Optional; where a theme places it is the theme's choice (the default theme renders it directly after the header, only when <see cref="SiteLayoutModel.Search"/> is not null).</summary>
[OptionalSlot]
public abstract class SearchForm : ForgeTemplate<SearchFormModel>;
