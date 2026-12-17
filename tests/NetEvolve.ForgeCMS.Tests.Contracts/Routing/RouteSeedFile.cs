namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

/// <summary>A file of a route index contract test.</summary>
/// <param name="Path">
/// The path relative to the content root, including the collection folder. A file whose name does not end with
/// <c>.md</c> is a non-Markdown file, a candidate for a page-local asset.
/// </param>
/// <param name="FrontMatter">The front matter; values are strings, booleans or nested dictionaries.</param>
/// <param name="Body">The Markdown body.</param>
public sealed record RouteSeedFile(string Path, IReadOnlyDictionary<string, object?> FrontMatter, string Body = "");
