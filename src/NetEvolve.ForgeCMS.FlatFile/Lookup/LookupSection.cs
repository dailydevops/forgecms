namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Content and front matter of an <c>_index.md</c>, exposed to templates as <c>Section</c>.</summary>
/// <param name="Path">The path of the <c>_index.md</c> relative to the content root.</param>
/// <param name="FrontMatter">The front matter of the <c>_index.md</c>.</param>
/// <param name="Body">The Markdown body of the <c>_index.md</c>.</param>
public sealed record LookupSection(ContentPath Path, IReadOnlyDictionary<string, object?> FrontMatter, string Body);
