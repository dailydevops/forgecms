namespace NetEvolve.ForgeCMS.Abstractions.Search;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="SearchForm"/>.</summary>
/// <param name="Action">The site-relative address of the search page.</param>
/// <param name="Query">The current query text to prefill, or empty.</param>
/// <param name="ParameterName">The name of the query parameter.</param>
public sealed record SearchFormModel(string Action, string Query, string ParameterName = "q") : ForgeModel;
