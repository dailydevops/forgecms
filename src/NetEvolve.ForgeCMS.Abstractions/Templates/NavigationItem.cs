namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One navigation entry.</summary>
/// <param name="Title">The visible text.</param>
/// <param name="Url">The target URL.</param>
public sealed record NavigationItem(string Title, Uri Url);
