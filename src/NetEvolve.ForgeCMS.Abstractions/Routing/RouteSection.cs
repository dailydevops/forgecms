namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Content and front matter of a section file (<c>_index.md</c>), exposed to templates as <c>Section</c>.</summary>
/// <param name="Path">The path of the section file relative to the content root.</param>
/// <param name="FrontMatter">The front matter of the section file.</param>
/// <param name="Body">The Markdown body of the section file.</param>
public sealed record RouteSection(ContentPath Path, IReadOnlyDictionary<string, object?> FrontMatter, string Body);
