namespace NetEvolve.ForgeCMS.FlatFile.Content;

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Localization;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>
/// Immutable snapshot of all content files: path to item without body (the body is read lazily), plus the
/// diagnostics of the scan. The path to id map is what lets a store name the id of a deleted file.
/// </summary>
internal sealed class ContentIndex
{
    private static readonly Guid IdNamespace = new("5b0d3c1a-8f4e-4d6b-9a52-7e1c0f3b2d44");

    private ContentIndex(
        IReadOnlyDictionary<string, ContentItem> items,
        IReadOnlyList<ContentDiagnostic> diagnostics,
        IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)>? parsed = null
    )
    {
        Items = items;
        Diagnostics = diagnostics;
        Parsed = parsed ?? new Dictionary<string, (FrontMatterDocument, string)>();
    }

    public static ContentIndex Empty { get; } = new(new Dictionary<string, ContentItem>(), []);

    /// <summary>
    /// The parsed files of the last scan (the body only of section files), kept so that a file that cannot be read
    /// later keeps its entry.
    /// </summary>
    public IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)> Parsed { get; }

    public IReadOnlyDictionary<string, ContentItem> Items { get; }

    public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }

    /// <summary>Derives the id of a file without <c>id</c> key: a name-based GUID over the content path (SHA-256).</summary>
    public static Guid DeriveId(string path)
    {
        Span<byte> input = stackalloc byte[16 + Encoding.UTF8.GetMaxByteCount(path.Length)];
        _ = IdNamespace.TryWriteBytes(input, bigEndian: true, out _);
        var length = 16 + Encoding.UTF8.GetBytes(path, input[16..]);
        Span<byte> hash = stackalloc byte[32];
        _ = SHA256.HashData(input[..length], hash);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>The front matter key of the stored owner.</summary>
    internal const string OwnerKey = "owner";

    /// <summary>Reads the owner of a file: a valid subject identifier, or <see langword="null"/> when absent or invalid.</summary>
    internal static string? OwnerOf(FrontMatterDocument document) =>
        document.Metadata.TryGetValue(OwnerKey, out var value)
        && value is string text
        && CmsActor.IsValidSubjectId(text)
            ? text
            : null;

    /// <summary>Tells whether a file has an <c>owner</c> entry that is not usable as a subject identifier.</summary>
    internal static bool HasInvalidOwner(FrontMatterDocument document) =>
        document.Metadata.TryGetValue(OwnerKey, out var value) && value is not null && OwnerOf(document) is null;

    public static string VersionOf(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Builds an item from the bytes of a file.</summary>
    /// <exception cref="FrontMatterException">The front matter is invalid.</exception>
    public static ContentItem ToItem(
        string path,
        string collection,
        ReadOnlySpan<byte> bytes,
        bool withBody,
        string? fallbackTitle,
        string? language = null
    ) =>
        ToItem(
            path,
            collection,
            FrontMatterReader.Read(Encoding.UTF8.GetString(bytes)),
            VersionOf(bytes),
            withBody,
            fallbackTitle,
            language
        );

    /// <summary>Adds or replaces an item; <paramref name="document"/> is what a later scan keeps if the file becomes unreadable.</summary>
    public ContentIndex With(ContentItem item, FrontMatterDocument document) =>
        new(
            new Dictionary<string, ContentItem>(Items, StringComparer.Ordinal) { [item.Path.Value] = item },
            Diagnostics,
            new Dictionary<string, (FrontMatterDocument, string)>(Parsed, StringComparer.Ordinal)
            {
                [item.Path.Value] = (Retain(item.Path.Value, document), item.Version!.Value.Value),
            }
        );

    public ContentIndex Without(string path)
    {
        var items = new Dictionary<string, ContentItem>(Items, StringComparer.Ordinal);
        _ = items.Remove(path);
        var parsed = new Dictionary<string, (FrontMatterDocument, string)>(Parsed, StringComparer.Ordinal);
        _ = parsed.Remove(path);
        return new(items, Diagnostics, parsed);
    }

    /// <summary>
    /// Scans every collection folder. Files are read in parallel; broken files become diagnostics. A file that exists
    /// but cannot be read keeps the entry it has in <paramref name="previous"/>.
    /// </summary>
    public static ContentIndex Build(
        PathGuard guard,
        SiteConfiguration configuration,
        int maxDegreeOfParallelism,
        ContentIndex? previous = null,
        ReservedPrefixSet? reserved = null,
        ContentTypeRegistry? contentTypes = null
    )
    {
        var kept = new Dictionary<string, (FrontMatterDocument Document, string Version)>(StringComparer.Ordinal);
        var diagnostics = new ConcurrentBag<ContentDiagnostic>();
        var items = new Dictionary<string, ContentItem>(StringComparer.Ordinal);
        var languages = new FileLanguages(configuration);
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism };
        foreach (var collection in configuration.Collections)
        {
            string folder;
            try
            {
                folder = guard.Resolve(collection.Folder);
            }
            catch (InvalidContentPathException ex)
            {
                diagnostics.Add(
                    new(ContentDiagnostic.SymbolicLink, ex.Message, collection.Folder)
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "blocked"),
                            ("file", collection.Folder),
                            ("detail", ex.Message)
                        ),
                    }
                );
                continue;
            }

            if (!Directory.Exists(folder) && !languages.HasLanguageFolder(guard, collection))
            {
                diagnostics.Add(
                    new(
                        ContentDiagnostic.MissingFolder,
                        $"The collection folder '{collection.Folder}' does not exist.",
                        collection.Folder
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", collection.Folder)),
                    }
                );
                continue;
            }

            var (pages, _) = languages.Scan(guard, configuration, collection, false, diagnostics);
            var files = pages.Select(p => p.Real).ToList();
            var parsed = new ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)>(
                StringComparer.Ordinal
            );
            _ = Parallel.ForEach(files, options, path =>
                Read(guard, path, parsed, diagnostics, previous?.Parsed, contentTypes, collection.Name)
            );

            var titles = DefaultTitles(collection, pages, parsed, diagnostics, reserved);
            var languageOf = pages.ToDictionary(p => p.Real, p => p.Language?.Tag, StringComparer.Ordinal);
            foreach (var (path, (document, version)) in parsed)
            {
                kept[path] = (Retain(path, document), version);
                items[path] = ToItem(
                    path,
                    collection.Name,
                    document,
                    version,
                    withBody: false,
                    titles.GetValueOrDefault(path),
                    languageOf.GetValueOrDefault(path)
                );
            }
        }

        return new(
            items,
            [.. diagnostics.OrderBy(d => d.Path, StringComparer.Ordinal).ThenBy(d => d.Code, StringComparer.Ordinal)],
            kept
        );
    }

    internal static ContentItem ToItem(
        string path,
        string collection,
        FrontMatterDocument document,
        string version,
        bool withBody,
        string? fallbackTitle,
        string? language = null
    ) =>
        new()
        {
            Language = language,
            OwnerId = OwnerOf(document),
            Id = new ContentId(document.Id ?? DeriveId(path)),
            Collection = collection,
            Path = new ContentPath(path),
            Title = document.Title ?? fallbackTitle ?? System.IO.Path.GetFileNameWithoutExtension(path),
            Date = document.Date,
            Order = document.Order,
            Draft = document.Draft,
            // The owner is its own property; an existing free-text "author" stays ordinary metadata.
            Metadata = document.Metadata.ContainsKey(OwnerKey)
                ? document
                    .Metadata.Where(p => p.Key != OwnerKey)
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)
                : document.Metadata,
            Body = withBody ? document.Body : string.Empty,
            Version = new ContentVersion(version),
        };

    /// <summary>
    /// Collects the Markdown files below a collection folder; non-Markdown files go to <paramref name="assets"/>
    /// when it is given. Symbolic links and hidden entries are skipped.
    /// </summary>
    internal static void Walk(
        DirectoryInfo directory,
        string relative,
        SiteConfiguration configuration,
        CollectionDefinition collection,
        List<string> files,
        List<string>? assets,
        ConcurrentBag<ContentDiagnostic> diagnostics,
        string? languageFolder = null
    )
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            var path = relative + "/" + entry.Name;
            if (entry.Name[0] == '.')
            {
                continue;
            }

            if (PathGuard.IsLink(entry))
            {
                diagnostics.Add(
                    new(ContentDiagnostic.SymbolicLink, $"'{path}' is a symbolic link and is ignored.", path)
                    {
                        Arguments = ContentDiagnosticArguments.Of(("kind", "ignored"), ("file", path)),
                    }
                );
            }
            else if (entry is DirectoryInfo child)
            {
                // A folder that is the root of another collection belongs to that collection.
                // In a language folder (such as de/ above the collection folder) the folder is compared without it.
                var logical = languageFolder is null ? path : path[languageFolder.Length..];
                if (!configuration.Collections.Any(c => c != collection && c.Folder == logical))
                {
                    Walk(child, path, configuration, collection, files, assets, diagnostics, languageFolder);
                }
            }
            else if (entry.Name.EndsWith(".md", StringComparison.Ordinal))
            {
                if (ContentPath.TryCreate(path, out _))
                {
                    files.Add(path);
                }
                else
                {
                    diagnostics.Add(
                        new(ContentDiagnostic.InvalidPath, $"'{path}' is not a valid content path.", path)
                        {
                            Arguments = ContentDiagnosticArguments.Of(("file", path)),
                        }
                    );
                }
            }
            else if (assets is not null && Abstractions.Assets.AssetPath.TryCreate(path, out _))
            {
                assets.Add(path);
            }
        }
    }

    /// <summary>Drops the body of a parsed file unless it is a section file, whose body the route index needs.</summary>
    internal static FrontMatterDocument Retain(string path, FrontMatterDocument document) =>
        path.EndsWith("/_index.md", StringComparison.Ordinal) ? document : document with { Body = string.Empty };

    /// <summary>
    /// Reads and parses one file. A file that is gone is skipped silently (the scan lists it as deleted); a file that
    /// exists but cannot be read is reported and, when <paramref name="previous"/> knows it, keeps that entry.
    /// </summary>
    internal static void Read(
        PathGuard guard,
        string path,
        ConcurrentDictionary<string, (FrontMatterDocument, string)> parsed,
        ConcurrentBag<ContentDiagnostic> diagnostics,
        IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)>? previous = null,
        ContentTypeRegistry? contentTypes = null,
        string? collection = null
    )
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(guard.Resolve(path));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(
                new(ContentDiagnostic.Unreadable, $"'{path}' cannot be read: {ex.Message}", path)
                {
                    Arguments = ContentDiagnosticArguments.Of(("file", path), ("detail", ex.Message)),
                }
            );
            if (previous is not null && previous.TryGetValue(path, out var old))
            {
                parsed[path] = old;
            }

            return;
        }

        try
        {
            var document = FrontMatterReader.Read(Encoding.UTF8.GetString(bytes));
            var version = VersionOf(bytes);
            // An item that does not match the content type of its collection is left out, like invalid front matter.
            if (
                contentTypes is not null
                && collection is not null
                && contentTypes.Validate(ToItem(path, collection, document, version, false, null))
                    is { Count: > 0 } errors
            )
            {
                var detail = string.Join("; ", errors.Select(e => $"{e.Field}: {e.Message}"));
                diagnostics.Add(
                    new(
                        ContentDiagnostic.InvalidFrontMatter,
                        $"'{path}' is skipped: the front matter does not match its content type ({detail})",
                        path
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", path), ("detail", detail)),
                    }
                );
                return;
            }

            parsed[path] = (document, version);
            if (HasInvalidOwner(document))
            {
                diagnostics.Add(
                    new(
                        ContentDiagnostic.InvalidOwner,
                        $"'{path}' has an 'owner' that is not a valid subject identifier; the item is read as having no owner.",
                        path
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", path)),
                    }
                );
            }
        }
        catch (FrontMatterException ex)
        {
            diagnostics.Add(
                new(
                    ContentDiagnostic.InvalidFrontMatter,
                    $"'{path}' is skipped: {ex.Message}",
                    path,
                    ex.Line,
                    ex.Column
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("file", path), ("detail", ex.Message)),
                }
            );
        }
    }

    // Files without a title get the default title of the page lookup; its warnings (collisions included) are reported too.
    // The lookup runs once per language on the language-neutral paths; titles and warnings are named by the real files.
    private static Dictionary<string, string> DefaultTitles(
        CollectionDefinition collection,
        List<ScannedFile> pages,
        ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)> parsed,
        ConcurrentBag<ContentDiagnostic> diagnostics,
        ReservedPrefixSet? reserved
    )
    {
        var prefix = collection.Folder + "/";
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in pages.Where(p => parsed.ContainsKey(p.Real)).GroupBy(p => p.Language?.Tag))
        {
            var real = group.ToDictionary(p => p.Neutral, p => p.Real, StringComparer.Ordinal);
            var result = ContentIndexBuilder.Build(
                collection,
                group.Select(p => new LookupFile(p.Neutral[prefix.Length..], parsed[p.Real].Document.Values)),
                reserved
            );
            foreach (var warning in result.Warnings)
            {
                var neutral = prefix + warning.Path;
                diagnostics.Add(
                    new(warning.Code, warning.Message, real.GetValueOrDefault(neutral, neutral))
                    {
                        Arguments = warning.Arguments,
                    }
                );
            }

            foreach (var entry in result.Entries.Where(e => e.Kind != LookupEntryKind.PageAsset))
            {
                titles[real.GetValueOrDefault(entry.Path.Value, entry.Path.Value)] = entry.Title;
            }
        }

        return titles;
    }
}
