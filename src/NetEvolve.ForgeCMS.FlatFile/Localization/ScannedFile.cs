namespace NetEvolve.ForgeCMS.FlatFile.Localization;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>A scanned file with the language it belongs to and its language-neutral path.</summary>
/// <param name="Real">The path relative to the content root as it is on disk.</param>
/// <param name="Neutral">The language-neutral path (no suffix, no language folder), for example <c>pages/about.md</c>.</param>
/// <param name="Language">The language, or <see langword="null"/> for a site without a language list.</param>
/// <param name="InLanguageFolder">Whether the file lies in a language folder (it then belongs to that language only).</param>
internal sealed record ScannedFile(string Real, string Neutral, SiteLanguage? Language, bool InLanguageFolder);
