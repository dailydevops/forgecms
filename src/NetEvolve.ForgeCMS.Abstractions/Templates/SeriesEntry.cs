namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One post of a series.</summary>
/// <param name="Title">The post title.</param>
/// <param name="Url">The post address.</param>
/// <param name="IsCurrent">Whether this is the post being shown.</param>
public sealed record SeriesEntry(string Title, Uri Url, bool IsCurrent);
