namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>What a visitor gets at the address of a language for which a page has no published translation.</summary>
public enum MissingTranslationMode
{
    /// <summary>
    /// The published page of the default language is served at the prefixed address: canonical points to the default
    /// address, <c>lang</c> is the default language, the page is neither an <c>hreflang</c> alternate nor part of the
    /// sitemap. This is the default.
    /// </summary>
    Fallback = 0,

    /// <summary>The address is not found.</summary>
    NotFound = 1,
}
