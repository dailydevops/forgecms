namespace NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>The reassembled result of <see cref="TranslationDocument.Reassemble"/>.</summary>
/// <param name="FrontMatterValues">The front matter values in the order they were given to <see cref="TranslationDocument.Create"/>.</param>
/// <param name="Body">The Markdown body.</param>
public sealed record TranslatedContent(IReadOnlyList<string> FrontMatterValues, string Body);
