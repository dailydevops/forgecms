namespace NetEvolve.ForgeCMS.Authors;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>The language prefix of author addresses: the default language has none, the others carry their own.</summary>
internal static class AuthorUrls
{
    /// <summary>Gets the prefix (<c>/de</c> or empty) of a language on a site; empty for a single-language site or an unknown tag.</summary>
    internal static string Prefix(SiteConfiguration site, string? language)
    {
        ArgumentNullException.ThrowIfNull(site);
        return
            language is not null
            && site.IsMultilingual
            && !string.Equals(language, site.Language, StringComparison.OrdinalIgnoreCase)
            && site.FindLanguage(language) is { } found
            ? "/" + found.Prefix
            : string.Empty;
    }
}
