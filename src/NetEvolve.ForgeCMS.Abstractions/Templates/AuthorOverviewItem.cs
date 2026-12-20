namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>An author with the address of the author page.</summary>
/// <param name="Name">The display name.</param>
/// <param name="Url">The address of the author page.</param>
/// <param name="Count">The number of published items of the author.</param>
public sealed record AuthorOverviewItem(string Name, Uri Url, int Count);
