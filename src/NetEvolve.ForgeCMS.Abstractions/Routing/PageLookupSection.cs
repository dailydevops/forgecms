namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Content and front matter of an <c>_index.md</c>.</summary>
internal sealed record PageLookupSection(
    ContentPath Path,
    IReadOnlyDictionary<string, object?> FrontMatter,
    string Body
);
