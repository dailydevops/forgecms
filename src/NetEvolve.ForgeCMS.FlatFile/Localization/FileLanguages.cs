namespace NetEvolve.ForgeCMS.FlatFile.Localization;

using System.Collections.Concurrent;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>
/// The language rules of the file system layout (WP-211b): which language a file has, which files a collection
/// has, and the address prefix of a language. A site without a language list, or with one entry, is a
/// single-language site: <see cref="Active"/> is <see langword="false"/> and no file is looked at for a language.
/// </summary>
internal sealed class FileLanguages
{
    /// <summary>The rules of a single-language site.</summary>
    public static FileLanguages Single { get; } = new(null);

    private readonly SiteConfiguration? _configuration;

    public FileLanguages(SiteConfiguration? configuration)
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
    public CollectionDefinition? CollectionOf(IReadOnlyList<CollectionDefinition> collections, string path)
    {
        var found = Match(collections, path);
        if (
            found is null
            && Active
            && path.IndexOf('/', StringComparison.Ordinal) is var slash and > 0
            && ByMarker(path[..slash]) is not null
        )
        {
            found = Match(collections, path[(slash + 1)..]);
        }

        return found;
    }

    private static CollectionDefinition? Match(IReadOnlyList<CollectionDefinition> collections, string path) =>
        collections
            .Where(c => path.StartsWith(c.Folder + "/", StringComparison.Ordinal))
            .OrderByDescending(c => c.Folder.Length)
            .FirstOrDefault();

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

    // The language folder above the collection folder, if the path has one, and the path without it.
    private (SiteLanguage? Folder, string Neutral) SplitFolder(CollectionDefinition collection, string path)
    {
        if (path.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
        {
            return (null, path);
        }

        var slash = path.IndexOf('/', StringComparison.Ordinal);
        if (slash > 0 && ByMarker(path[..slash]) is { } language)
        {
            var rest = path[(slash + 1)..];
            if (rest.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
            {
                return (language, rest);
            }
        }

        return (null, path);
    }

    private (SiteLanguage? Language, string Neutral, bool Ignored) Classify(
        CollectionDefinition collection,
        string path,
        List<ContentDiagnostic>? report
    )
    {
        if (!Active)
        {
            return (null, path, false);
        }

        var (folder, neutral) = SplitFolder(collection, path);

        SiteLanguage? suffix = null;
        if (neutral.EndsWith(".md", StringComparison.Ordinal))
        {
            var name = neutral[(neutral.LastIndexOf('/', StringComparison.Ordinal) + 1)..^3];
            var dot = name.LastIndexOf('.', StringComparison.Ordinal);
            if (dot > 0)
            {
                var marker = name[(dot + 1)..];
                suffix = ByMarker(marker);
                if (suffix is not null)
                {
                    neutral = neutral[..^(3 + marker.Length + 1)] + ".md";
                }
                else if (report is not null && SiteLanguage.IsValidTag(marker))
                {
                    report.Add(
                        new(
                            ContentDiagnosticCodes.UnknownLanguage,
                            $"'{path}' ends with '.{marker}', which looks like a language but is not configured; the suffix stays part of the name.",
                            path
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "suffix"),
                                ("file", path),
                                ("marker", marker)
                            ),
                        }
                    );
                }
            }
        }

        if (suffix is not null && folder is not null && suffix != folder)
        {
            report?.Add(
                new(
                    ContentDiagnosticCodes.ConflictingLanguage,
                    $"'{path}' has the language suffix '{suffix.Prefix}' and lies in the language folder '{folder.Prefix}'; it is ignored.",
                    path
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("file", path),
                        ("suffix", suffix.Prefix),
                        ("folder", folder.Prefix)
                    ),
                }
            );
            return (null, neutral, true);
        }

        return (suffix ?? folder ?? Default, neutral, false);
    }

    /// <summary>
    /// Collects the files of a collection: the collection folder itself and, for a site with languages, the language
    /// folders above it. Files that are ignored or collide are reported and left out.
    /// </summary>
    /// <param name="guard">The path guard.</param>
    /// <param name="configuration">The site configuration.</param>
    /// <param name="collection">The collection.</param>
    /// <param name="withAssets">Whether non-Markdown files are collected too.</param>
    /// <param name="diagnostics">Receives every problem found.</param>
    /// <returns>The Markdown files and the assets.</returns>
    public (List<ScannedFile> Pages, List<ScannedFile> Assets) Scan(
        PathGuard guard,
        SiteConfiguration configuration,
        CollectionDefinition collection,
        bool withAssets,
        ConcurrentBag<ContentDiagnostic> diagnostics
    )
    {
        var pages = new List<ScannedFile>();
        var assets = new List<ScannedFile>();
        var files = new List<string>();
        var found = withAssets ? new List<string>() : null;
        if (TryFolder(guard, collection.Folder, out var folder))
        {
            ContentIndex.Walk(
                new DirectoryInfo(folder),
                collection.Folder,
                configuration,
                collection,
                files,
                found,
                diagnostics
            );
        }

        if (!Active)
        {
            pages.AddRange(files.Select(f => new ScannedFile(f, f, null, false)));
            assets.AddRange((found ?? []).Select(a => new ScannedFile(a, a, null, false)));
            return (pages, assets);
        }

        foreach (var directory in TopFolders(guard))
        {
            var language = ByMarker(directory);
            var relative = directory + "/" + collection.Folder;
            if (language is null)
            {
                if (!IsUnknownLanguageFolder(configuration, directory) || !TryFolder(guard, relative, out var unknown))
                {
                    continue;
                }

                var skipped = new List<string>();
                ContentIndex.Walk(
                    new DirectoryInfo(unknown),
                    relative,
                    configuration,
                    collection,
                    skipped,
                    null,
                    diagnostics,
                    directory + "/"
                );
                foreach (var path in skipped)
                {
                    diagnostics.Add(
                        new(
                            ContentDiagnosticCodes.UnknownLanguage,
                            $"'{path}' lies in the folder '{directory}', which looks like a language but is not configured; the file is not served as a translation.",
                            path
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "folder"),
                                ("file", path),
                                ("marker", directory)
                            ),
                        }
                    );
                }

                continue;
            }

            if (TryFolder(guard, relative, out var languageFolder))
            {
                ContentIndex.Walk(
                    new DirectoryInfo(languageFolder),
                    relative,
                    configuration,
                    collection,
                    files,
                    found,
                    diagnostics,
                    directory + "/"
                );
            }
        }

        var report = new List<ContentDiagnostic>();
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
                            ContentDiagnostic.DuplicateRoute,
                            $"'{group.Key.Neutral}' is claimed by several files of one language and is not served: {names}.",
                            file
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

        foreach (var asset in found ?? [])
        {
            var (language, neutral, ignored) = Classify(collection, asset, null);
            if (!ignored)
            {
                assets.Add(
                    new(asset, neutral, language, !asset.StartsWith(collection.Folder + "/", StringComparison.Ordinal))
                );
            }
        }

        foreach (var d in report)
        {
            diagnostics.Add(d);
        }

        return (pages, assets);
    }

    /// <summary>Gets whether a language folder above the collection folder exists, so that the collection has content without a shared folder.</summary>
    public bool HasLanguageFolder(PathGuard guard, CollectionDefinition collection) =>
        Active
        && TopFolders(guard).Any(d => ByMarker(d) is not null && TryFolder(guard, d + "/" + collection.Folder, out _));

    // Only a folder directly below the content root whose name has the form of a language tag can be a language folder.
    private static bool IsUnknownLanguageFolder(SiteConfiguration configuration, string name) =>
        SiteLanguage.IsValidTag(name)
        && !configuration.Collections.Any(c =>
            string.Equals(c.Folder.Split('/', 2)[0], name, StringComparison.OrdinalIgnoreCase)
        );

    private static IEnumerable<string> TopFolders(PathGuard guard)
    {
        var names = new List<string>();
        try
        {
            foreach (var entry in new DirectoryInfo(guard.Root).EnumerateDirectories())
            {
                if (entry.Name[0] != '.' && !PathGuard.IsLink(entry))
                {
                    names.Add(entry.Name);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return names.Where(n => SiteLanguage.IsValidTag(n)).Order(StringComparer.Ordinal);
    }

    private static bool TryFolder(PathGuard guard, string relative, out string folder)
    {
        try
        {
            folder = guard.Resolve(relative);
            return Directory.Exists(folder);
        }
        catch (InvalidContentPathException)
        {
            folder = string.Empty;
            return false;
        }
    }
}
