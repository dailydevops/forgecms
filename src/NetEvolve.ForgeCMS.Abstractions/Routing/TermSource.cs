namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>A publicly listed item as input of <see cref="TermMap"/>.</summary>
/// <param name="Path">The content path of the item.</param>
/// <param name="Title">The title, the last sort key after the date.</param>
/// <param name="Date">The date, or <see langword="null"/>; items without a date come last.</param>
/// <param name="FrontMatter">The front matter of the item itself; the keys <c>tags</c> and <c>categories</c> are read.</param>
public sealed record TermSource(
    ContentPath Path,
    string Title,
    DateTimeOffset? Date,
    IReadOnlyDictionary<string, object?> FrontMatter
);
