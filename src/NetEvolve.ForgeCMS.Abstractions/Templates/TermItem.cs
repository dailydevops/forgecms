namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A tag or category with the address of its term page.</summary>
/// <param name="Name">The term as written.</param>
/// <param name="Url">The address of the term page.</param>
/// <param name="Count">The number of published items with the term, or <see langword="null"/> when unknown.</param>
public sealed record TermItem(string Name, Uri Url, int? Count = null);
