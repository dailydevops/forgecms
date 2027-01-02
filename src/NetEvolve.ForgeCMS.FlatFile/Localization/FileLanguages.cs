namespace NetEvolve.ForgeCMS.FlatFile.Localization;

using System.Collections.Concurrent;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>
/// <see cref="ContentLanguages"/> over the file system: collects the files of a collection.
/// </summary>
internal sealed class FileLanguages : ContentLanguages
{
    public FileLanguages(SiteConfiguration? configuration)
        : base(configuration) { }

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

        var report = new List<ContentDiagnosticEntry>();
        pages.AddRange(Pages(collection, files, report));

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
            diagnostics.Add(new(d.Code, d.Message, d.SourcePath) { Arguments = d.Arguments });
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
