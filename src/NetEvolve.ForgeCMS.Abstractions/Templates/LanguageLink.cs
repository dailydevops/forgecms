namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One entry of the language switcher.</summary>
/// <param name="Language">The language as a BCP 47 tag.</param>
/// <param name="Name">The visible name of the language.</param>
/// <param name="Url">The address of the current page in that language.</param>
/// <param name="IsCurrent">Whether this is the language being shown.</param>
public sealed record LanguageLink(string Language, string Name, Uri Url, bool IsCurrent);
