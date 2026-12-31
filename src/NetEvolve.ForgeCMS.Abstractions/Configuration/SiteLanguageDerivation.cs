namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>
/// The language rules of a content path, shared by the file system and the PostgreSQL provider: a language folder above the
/// collection folder or a language suffix before <c>.md</c> names the language, otherwise it is the default language.
/// </summary>
internal static class SiteLanguageDerivation
{
    /// <summary>The result of <see cref="Locate"/>.</summary>
    /// <param name="Language">The language; <see langword="null"/> for an ignored file.</param>
    /// <param name="Neutral">The path without language folder and suffix.</param>
    /// <param name="Ignored">Whether folder and suffix name different languages.</param>
    /// <param name="Folder">The language of the folder above the collection, if any.</param>
    /// <param name="Suffix">The configured language of the suffix, if any.</param>
    /// <param name="UnknownSuffix">A suffix that has the form of a language tag but is not configured.</param>
    internal readonly record struct Location(
        SiteLanguage? Language,
        string Neutral,
        bool Ignored,
        SiteLanguage? Folder,
        SiteLanguage? Suffix,
        string? UnknownSuffix
    );

    /// <summary>Finds the language whose prefix equals a marker, ignoring case.</summary>
    internal static SiteLanguage? ByMarker(SiteConfiguration configuration, string marker) =>
        configuration.Languages.FirstOrDefault(l =>
            string.Equals(l.Prefix, marker, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>Finds the collection a path belongs to (the longest folder wins), also through a language folder.</summary>
    internal static CollectionDefinition? CollectionOf(
        SiteConfiguration configuration,
        IReadOnlyList<CollectionDefinition> collections,
        string path
    )
    {
        var found = Match(collections, path);
        if (
            found is null
            && path.IndexOf('/', StringComparison.Ordinal) is var slash and > 0
            && ByMarker(configuration, path[..slash]) is not null
        )
        {
            found = Match(collections, path[(slash + 1)..]);
        }

        return found;
    }

    /// <summary>Gets the language tag of a content path; <see langword="null"/> without several languages, outside every collection or for an ignored file.</summary>
    internal static string? LanguageOf(SiteConfiguration? configuration, string path)
    {
        if (
            configuration is not { IsMultilingual: true }
            || CollectionOf(configuration, configuration.Collections, path) is not { } collection
        )
        {
            return null;
        }

        return Locate(configuration, collection, path) is { Ignored: false } location ? location.Language?.Tag : null;
    }

    /// <summary>Classifies a path below a collection folder of a site with several languages.</summary>
    internal static Location Locate(SiteConfiguration configuration, CollectionDefinition collection, string path)
    {
        var (folder, neutral) = SplitFolder(configuration, collection, path);

        SiteLanguage? suffix = null;
        string? unknown = null;
        if (neutral.EndsWith(".md", StringComparison.Ordinal))
        {
            var name = neutral[(neutral.LastIndexOf('/', StringComparison.Ordinal) + 1)..^3];
            var dot = name.LastIndexOf('.', StringComparison.Ordinal);
            if (dot > 0)
            {
                var marker = name[(dot + 1)..];
                suffix = ByMarker(configuration, marker);
                if (suffix is not null)
                {
                    neutral = neutral[..^(3 + marker.Length + 1)] + ".md";
                }
                else if (SiteLanguage.IsValidTag(marker))
                {
                    unknown = marker;
                }
            }
        }

        return suffix is not null && folder is not null && suffix != folder
            ? new(null, neutral, true, folder, suffix, unknown)
            : new(
                suffix ?? folder ?? configuration.FindLanguage(configuration.Language),
                neutral,
                false,
                folder,
                suffix,
                unknown
            );
    }

    // The language folder above the collection folder, if the path has one, and the path without it.
    private static (SiteLanguage? Folder, string Neutral) SplitFolder(
        SiteConfiguration configuration,
        CollectionDefinition collection,
        string path
    )
    {
        if (path.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
        {
            return (null, path);
        }

        var slash = path.IndexOf('/', StringComparison.Ordinal);
        if (slash > 0 && ByMarker(configuration, path[..slash]) is { } language)
        {
            var rest = path[(slash + 1)..];
            if (rest.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
            {
                return (language, rest);
            }
        }

        return (null, path);
    }

    /// <summary>Finds the collection whose folder is the longest prefix of a path.</summary>
    internal static CollectionDefinition? Match(IReadOnlyList<CollectionDefinition> collections, string path) =>
        collections
            .Where(c => path.StartsWith(c.Folder + "/", StringComparison.Ordinal))
            .OrderByDescending(c => c.Folder.Length)
            .FirstOrDefault();
}
