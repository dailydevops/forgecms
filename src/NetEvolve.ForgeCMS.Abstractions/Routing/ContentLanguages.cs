namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// The language rules of the content layout (WP-211b): which language a file has and the address prefix of a
/// language. A site without a language list, or with one entry, is a single-language site:
/// <see cref="Active"/> is <see langword="false"/> and no file is looked at for a language.
/// </summary>
internal class ContentLanguages
{
    /// <summary>The rules of a single-language site.</summary>
    public static ContentLanguages Single { get; } = new(null);

    private readonly SiteConfiguration? _configuration;

    public ContentLanguages(SiteConfiguration? configuration)
    {
        if (configuration is { IsMultilingual: true })
        {
            _configuration = configuration;
            Default = configuration.FindLanguage(configuration.Language)!;
        }
    }

    /// <summary>Gets whether the site has several languages.</summary>
    public bool Active => _configuration is not null;

    /// <summary>Gets the default language; <see langword="null"/> for a single-language site.</summary>
    public SiteLanguage? Default { get; }

    /// <summary>Gets the configured languages in the order written; empty for a single-language site.</summary>
    public IReadOnlyList<SiteLanguage> Languages => _configuration?.Languages ?? [];

    /// <summary>Finds the language whose tag equals a marker, ignoring case.</summary>
    public SiteLanguage? ByMarker(string marker) =>
        _configuration?.Languages.FirstOrDefault(l =>
            string.Equals(l.Prefix, marker, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>Gets an address with the prefix of a language; the default language has none.</summary>
    public string Prefixed(SiteLanguage? language, string address) =>
        language is null || language == Default ? address
        : address == "/" ? $"/{language.Prefix}/"
        : $"/{language.Prefix}{address}";

    /// <summary>Gets the first segment of an address, or <see langword="null"/>.</summary>
    internal static string? FirstSegment(string address)
    {
        if (address.Length < 2 || address[0] != '/')
        {
            return null;
        }

        var end = address.IndexOf('/', 1, StringComparison.Ordinal);
        return end < 0 ? address[1..] : address[1..end];
    }

    /// <summary>Finds the language other than the default whose prefix is the first segment of an address.</summary>
    public SiteLanguage? OtherPrefix(string address) =>
        FirstSegment(address) is { } segment && ByMarker(segment) is { } language && language != Default
            ? language
            : null;

    /// <summary>Finds the collection a path belongs to (the longest folder wins), also through a language folder.</summary>
    public CollectionDefinition? CollectionOf(IReadOnlyList<CollectionDefinition> collections, string path) =>
        _configuration is null
            ? SiteLanguageDerivation.Match(collections, path)
            : SiteLanguageDerivation.CollectionOf(_configuration, collections, path);

    /// <summary>
    /// Classifies a file below a collection folder (also through a language folder). Nothing is reported.
    /// </summary>
    /// <returns>The language (<see langword="null"/> for a single-language site or an ignored file) and the neutral path.</returns>
    public (SiteLanguage? Language, string Neutral, bool Ignored) Locate(
        CollectionDefinition collection,
        string path
    ) => Classify(collection, path, null);

    /// <summary>Gets the language-neutral path of a file in a collection; the path itself for a single-language site.</summary>
    public string NeutralOf(IReadOnlyList<CollectionDefinition> collections, string path) =>
        Active && CollectionOf(collections, path) is { } collection ? Classify(collection, path, null).Neutral : path;

    protected (SiteLanguage? Language, string Neutral, bool Ignored) Classify(
        CollectionDefinition collection,
        string path,
        List<ContentDiagnosticEntry>? report
    )
    {
        if (!Active)
        {
            return (null, path, false);
        }

        var location = SiteLanguageDerivation.Locate(_configuration!, collection, path);
        if (location.UnknownSuffix is { } marker && report is not null)
        {
            report.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.UnknownLanguage,
                    path,
                    null,
                    null,
                    $"'{path}' ends with '.{marker}', which looks like a language but is not configured; the suffix stays part of the name."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "suffix"), ("file", path), ("marker", marker)),
                }
            );
        }

        if (location.Ignored)
        {
            report?.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.ConflictingLanguage,
                    path,
                    null,
                    null,
                    $"'{path}' has the language suffix '{location.Suffix!.Prefix}' and lies in the language folder '{location.Folder!.Prefix}'; it is ignored."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("file", path),
                        ("suffix", location.Suffix.Prefix),
                        ("folder", location.Folder.Prefix)
                    ),
                }
            );
        }

        return (location.Language, location.Neutral, location.Ignored);
    }

    // Only a folder directly below the content root whose name has the form of a language tag can be a language folder.
    public static bool IsUnknownLanguageFolder(SiteConfiguration configuration, string name) =>
        SiteLanguage.IsValidTag(name)
        && !configuration.Collections.Any(c =>
            string.Equals(c.Folder.Split('/', 2)[0], name, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>
    /// Classifies the Markdown files of a collection of a site with languages. Files that are ignored or collide are
    /// reported and left out.
    /// </summary>
    public List<ScannedFile> Pages(
        CollectionDefinition collection,
        IEnumerable<string> files,
        List<ContentDiagnosticEntry> report
    )
    {
        var pages = new List<ScannedFile>();
        foreach (
            var group in files
                .Select(f => (Real: f, Located: Classify(collection, f, report)))
                .Where(f => !f.Located.Ignored)
                .GroupBy(f => (f.Located.Language!.Tag, f.Located.Neutral))
        )
        {
            var list = group.OrderBy(f => f.Real, StringComparer.Ordinal).ToList();
            if (list.Count > 1)
            {
                var names = string.Join(", ", list.Select(f => f.Real));
                foreach (var (file, _) in list)
                {
                    report.Add(
                        new(
                            ContentDiagnosticSeverity.Warning,
                            ContentDiagnosticCodes.DuplicateRoute,
                            file,
                            null,
                            null,
                            $"'{group.Key.Neutral}' is claimed by several files of one language and is not served: {names}."
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "files"),
                                ("route", group.Key.Neutral),
                                ("files", names)
                            ),
                        }
                    );
                }

                continue;
            }

            var (real, (language, neutral, _)) = list[0];
            pages.Add(
                new(real, neutral, language, !real.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
            );
        }

        return pages;
    }
}
