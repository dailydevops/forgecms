namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>A visible author profile file as an index hands it to <see cref="AuthorMap"/>.</summary>
/// <param name="Path">The real path of the file; named in warnings.</param>
/// <param name="Stem">
/// The file name without folder, language suffix and extension (<c>jane-doe</c> for <c>authors/jane-doe.de.md</c>), or
/// <see langword="null"/> when the file does not lie directly in the profile folder.
/// </param>
/// <param name="FrontMatter">The front matter of the file; the body is never published.</param>
public sealed record AuthorSource(ContentPath Path, string? Stem, IReadOnlyDictionary<string, object?> FrontMatter);
