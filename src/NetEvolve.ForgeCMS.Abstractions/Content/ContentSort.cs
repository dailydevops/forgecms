namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Sort order of a content query.</summary>
/// <param name="Field">The field to sort by.</param>
/// <param name="Direction">The sort direction.</param>
public sealed record ContentSort(ContentSortField Field, SortDirection Direction);
