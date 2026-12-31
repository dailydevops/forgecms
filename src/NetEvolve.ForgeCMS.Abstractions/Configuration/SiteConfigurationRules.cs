namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// The rules of a site configuration that the constructors of the configuration types do not enforce. Every provider (the
/// YAML file and the <c>site_settings</c> row) applies them through this class, so that both reject the same input with the
/// same reason; each provider wraps the reason in its own exception and adds its own position.
/// </summary>
public static class SiteConfigurationRules
{
    /// <summary>The reason for an empty <c>languages</c> list.</summary>
    public const string EmptyLanguageList =
        "'languages' must not be an empty list; leave it out for a site with one language.";

    /// <summary>The reason for <c>missingTranslation</c> without at least two languages.</summary>
    public const string MissingTranslationWithoutLanguages =
        "'missingTranslation' has no effect without 'languages' with at least two entries.";

    /// <summary>The reason for <c>pagingSegment</c> together with <c>paging: query</c>.</summary>
    public const string PagingSegmentWithQuery = "'pagingSegment' has no effect together with 'paging: query'.";

    /// <summary>Gets the reason for a collection folder that is used twice.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The reason.</returns>
    public static string DuplicateFolder(string folder) => $"Duplicate collection folder '{folder}'.";

    /// <summary>Finds the first language other than the default whose prefix is reserved by the host.</summary>
    /// <param name="languages">The configured languages.</param>
    /// <param name="defaultLanguage">The default language tag.</param>
    /// <param name="reserved">The reserved prefixes, or <see langword="null"/> for the fixed ones.</param>
    /// <returns>The index of the language and the reason, or <see langword="null"/> when every prefix is free. A single language has no prefix in use.</returns>
    public static (int Index, string Reason)? ReservedLanguagePrefix(
        IReadOnlyList<SiteLanguage> languages,
        string defaultLanguage,
        ReservedPrefixSet? reserved
    )
    {
        ArgumentNullException.ThrowIfNull(languages);

        if (languages.Count < 2)
        {
            return null;
        }

        var set = reserved ?? ReservedPrefixSet.Default;
        for (var i = 0; i < languages.Count; i++)
        {
            var language = languages[i];
            if (
                !string.Equals(language.Tag, defaultLanguage, StringComparison.OrdinalIgnoreCase)
                && set.IsReserved("/" + language.Prefix)
            )
            {
                return (
                    i,
                    $"The prefix '/{language.Prefix}' of the language '{language.Tag}' is a reserved path prefix of the host."
                );
            }
        }

        return null;
    }
}
