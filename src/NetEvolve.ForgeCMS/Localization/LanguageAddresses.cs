namespace NetEvolve.ForgeCMS.Localization;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>
/// Address arithmetic for languages. A prefix is recognized only when it equals the configured lower-case prefix of a
/// language other than the default exactly (ordinal): <c>/DE/about</c> and <c>/xx/about</c> have none, and the default
/// language has no prefix at all. Nothing here reads a value of the request except the first segment it compares.
/// </summary>
internal static class LanguageAddresses
{
    /// <summary>
    /// Gets the language other than the default whose prefix is the first segment of the address (a path that starts
    /// with <c>/</c>), or <see langword="null"/> when there is none or the site is not multilingual.
    /// </summary>
    internal static SiteLanguage? PrefixedLanguage(SiteConfiguration site, string address)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(address);
        if (!site.IsMultilingual || address.Length < 2 || address[0] != '/')
        {
            return null;
        }

        var rest = address.AsSpan(1);
        var end = rest.IndexOf('/');
        var segment = end < 0 ? rest : rest[..end];
        foreach (var language in site.Languages)
        {
            if (!IsDefault(site, language) && segment.SequenceEqual(language.Prefix))
            {
                return language;
            }
        }

        return null;
    }

    /// <summary>Gets whether a language is the default language of the site.</summary>
    internal static bool IsDefault(SiteConfiguration site, SiteLanguage language) =>
        string.Equals(language.Tag, site.Language, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the configured tag of a language (never the value that came in), or the default language when the tag is
    /// <see langword="null"/> or unknown. Only a configured tag may reach a cache key or a file name.
    /// </summary>
    internal static string TagOf(SiteConfiguration site, string? tag) =>
        (tag is null ? null : site.FindLanguage(tag))?.Tag ?? site.FindLanguage(site.Language)?.Tag ?? site.Language;

    /// <summary>Adds the prefix of a language to an address: <c>/about</c> becomes <c>/de/about</c>, <c>/</c> becomes <c>/de/</c>.</summary>
    internal static string Prefixed(string tag, string address)
    {
        var prefix = CultureInfo.InvariantCulture.TextInfo.ToLower(tag);
        return address == "/" ? $"/{prefix}/" : $"/{prefix}{address}";
    }

    /// <summary>Removes the prefix of a language from an address: <c>/de/about</c> becomes <c>/about</c>, <c>/de/</c> and <c>/de</c> become <c>/</c>.</summary>
    internal static string Unprefixed(SiteLanguage language, string address)
    {
        var rest = address[(1 + language.Prefix.Length)..];
        return rest.Length == 0 ? "/" : rest;
    }
}
