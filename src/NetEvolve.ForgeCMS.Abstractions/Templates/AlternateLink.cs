namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>An alternate language version of the current page, for <c>hreflang</c>.</summary>
/// <param name="Language">The language as a BCP 47 tag.</param>
/// <param name="Url">The absolute address.</param>
public sealed record AlternateLink(string Language, Uri Url);
