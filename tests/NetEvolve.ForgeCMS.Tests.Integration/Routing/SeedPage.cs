namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>A synthetic content file of a routing test.</summary>
/// <param name="Path">The path relative to the content root, for example <c>pages/about.md</c>.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The Markdown body.</param>
/// <param name="FrontMatter">Further front matter; <c>draft</c>, <c>permalink</c>, <c>slot</c>, <c>summary</c>.</param>
/// <param name="Date">The date, or <see langword="null"/>.</param>
internal sealed record SeedPage(
    string Path,
    string Title,
    string Body = "",
    IReadOnlyDictionary<string, object?>? FrontMatter = null,
    DateTimeOffset? Date = null
);
