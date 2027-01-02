namespace NetEvolve.ForgeCMS.FlatFile.Content;

using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Localization;

/// <summary>
/// Stores content items as Markdown files with YAML front matter below the content root. The index holds the front
/// matter of all files; the body is read lazily by <see cref="GetAsync"/>, so <see cref="QueryAsync"/> returns items
/// with an empty <see cref="ContentItem.Body"/>. Every path is resolved through <see cref="PathGuard"/>.
/// </summary>
public sealed partial class FlatFileContentStore : IContentStore, IDisposable
{
    private readonly PathGuard _guard;
    private readonly ISiteConfigurationProvider _configuration;
    private readonly int _parallelism;
    private readonly ILogger<FlatFileContentStore> _logger;
    private readonly IContentDiagnosticsSink? _sink;
    private readonly ReservedPrefixSet? _reserved;
    private readonly ContentTypeRegistry? _contentTypes;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ContentIndex _index = ContentIndex.Empty;

    /// <summary>Initializes a new instance of the <see cref="FlatFileContentStore"/> class and builds the index.</summary>
    /// <param name="guard">The path guard of the content root.</param>
    /// <param name="configuration">The site configuration that defines the collections.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="sink">The diagnostics sink, or <see langword="null"/> when none is registered; the store then only logs.</param>
    /// <param name="reserved">The reserved prefixes the core registers; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="contentTypes">The registered content types; an item that does not match the type of its collection is left out of the index. <see langword="null"/> checks nothing.</param>
    public FlatFileContentStore(
        PathGuard guard,
        ISiteConfigurationProvider configuration,
        IOptions<FlatFileOptions> options,
        ILogger<FlatFileContentStore> logger,
        IContentDiagnosticsSink? sink = null,
        ReservedPrefixSet? reserved = null,
        ContentTypeRegistry? contentTypes = null
    )
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _guard = guard;
        _configuration = configuration;
        _parallelism = options.Value.MaxDegreeOfParallelism;
        _logger = logger;
        _sink = sink;
        _reserved = reserved;
        _contentTypes = contentTypes;
        _ = Rebuild();
    }

    /// <inheritdoc/>
    public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var relative = path.Value;
        if (!IsContentPath(relative))
        {
            return null;
        }

        var full = _guard.Resolve(relative);
        if (!_index.Items.TryGetValue(relative, out var indexed))
        {
            return null;
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(full, ct).ConfigureAwait(false);
            return ContentIndex.ToItem(
                relative,
                indexed.Collection,
                bytes,
                withBody: true,
                indexed.Title,
                indexed.Language
            );
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (FrontMatterException ex)
        {
            LogDiagnostic(_logger, ContentDiagnostic.InvalidFrontMatter, relative, ex.Line, ex.Column, ex.Message);
            ContentDiagnosticReporter.ReportFile(
                _sink,
                _logger,
                ContentDiagnosticReporter.ContentOwner,
                relative,
                [
                    new(
                        ContentDiagnostic.InvalidFrontMatter,
                        $"'{relative}' is skipped: {ex.Message}",
                        relative,
                        ex.Line,
                        ex.Column
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", relative), ("detail", ex.Message)),
                    },
                ]
            );
            return null;
        }
    }

    /// <inheritdoc/>
    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);

        // The configuration is only read for a folder filter, so a query without one never depends on it.
        var configuration = query.Folder is null ? null : _configuration.Current;
        var definition = configuration?.Collections.FirstOrDefault(c => c.Name == query.Collection);
        var languages = new FileLanguages(configuration);
        var matches = _index
            .Items.Values.Where(i =>
                i.Collection == query.Collection
                && (query.Language is null || string.Equals(i.Language, query.Language, StringComparison.Ordinal))
                && (query.IncludeDrafts || !i.Draft)
                && (query.OwnerId is null || string.Equals(i.OwnerId, query.OwnerId, StringComparison.Ordinal))
                && (
                    query.Folder is not { } folder
                    || (
                        definition is not null
                        && InFolder(
                            languages.NeutralOf(configuration!.Collections, i.Path.Value),
                            folder.Value,
                            definition
                        )
                    )
                )
            )
            .ToList();
        var items = Sort(matches, query.Sort).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return ValueTask.FromResult(new PagedResult<ContentItem>(items, matches.Count, query.Page, query.PageSize));
    }

    /// <inheritdoc/>
    public async ValueTask<ContentItem> SaveAsync(
        ContentItem item,
        ContentVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(item);

        if (item.Version != expectedVersion)
        {
            throw new ArgumentException("item.Version must equal expectedVersion.", nameof(item));
        }

        if (item.OwnerId is not null && !CmsActor.IsValidSubjectId(item.OwnerId))
        {
            throw new ArgumentException("item.OwnerId is not a valid subject identifier.", nameof(item));
        }

        var relative = item.Path.Value;
        RequireContentPath(relative);
        var collection = CollectionOf(relative)
            ?? throw new ArgumentException($"'{relative}' is not inside a collection folder.", nameof(item));
        if (collection.Name != item.Collection)
        {
            throw new ArgumentException(
                $"'{relative}' belongs to the collection '{collection.Name}', not '{item.Collection}'.",
                nameof(item)
            );
        }

        // The scan ignores such a file, so writing and indexing it would differ from the next rebuild.
        var languages = new FileLanguages(_configuration.Current);
        var (language, neutral, ignored) = languages.Locate(collection, relative);
        if (ignored)
        {
            throw new ArgumentException(
                $"'{relative}' has a language suffix that disagrees with its language folder.",
                nameof(item)
            );
        }

        var full = _guard.Resolve(relative);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!File.Exists(full))
            {
                if (expectedVersion is not null)
                {
                    throw new ContentNotFoundException(item.Path);
                }
            }
            else if (
                expectedVersion is null
                || ContentIndex.VersionOf(await File.ReadAllBytesAsync(full, ct).ConfigureAwait(false))
                    != expectedVersion.Value.Value
            )
            {
                throw new ContentConflictException(item.Path);
            }

            if (language is not null && IsClaimed(languages, collection, language, neutral, relative))
            {
                throw new ContentConflictException(item.Path);
            }

            var bytes = Encoding.UTF8.GetBytes(FrontMatterWriter.Write(ToDocument(item)));
            await AtomicFileWriter.WriteAsync(full, bytes, ct).ConfigureAwait(false);
            var saved = item with
            {
                Collection = collection.Name,
                Language = language?.Tag,
                Version = new ContentVersion(ContentIndex.VersionOf(bytes)),
            };
            _index = _index.With(
                saved with
                {
                    Body = string.Empty,
                },
                FrontMatterReader.Read(Encoding.UTF8.GetString(bytes))
            );
            ContentDiagnosticReporter.ReportFile(_sink, _logger, ContentDiagnosticReporter.ContentOwner, relative, []);
            return saved;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var relative = path.Value;
        RequireContentPath(relative);
        var full = _guard.Resolve(relative);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!File.Exists(full) || CollectionOf(relative) is null)
            {
                throw new ContentNotFoundException(path);
            }

            if (
                ContentIndex.VersionOf(await File.ReadAllBytesAsync(full, ct).ConfigureAwait(false))
                != expectedVersion.Value
            )
            {
                throw new ContentConflictException(path);
            }

            File.Delete(full);
            _index = _index.Without(relative);
            ContentDiagnosticReporter.ReportFile(_sink, _logger, ContentDiagnosticReporter.ContentOwner, relative, []);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // A scan serves none of two files of one language and page, so a second one is not written. Looks at the disk:
    // broken and already duplicated files are missing from the index but still count.
    private bool IsClaimed(
        FileLanguages languages,
        CollectionDefinition collection,
        SiteLanguage language,
        string neutral,
        string path
    )
    {
        var folder = neutral[..neutral.LastIndexOf('/', StringComparison.Ordinal)];
        var languageFolders = new DirectoryInfo(_guard.Root)
            .EnumerateDirectories()
            .Where(d => languages.ByMarker(d.Name) == language)
            .Select(d => d.Name + "/" + folder);

        foreach (var directory in languageFolders.Prepend(folder))
        {
            if (!FileLanguages.TryFolder(_guard, directory, out var full))
            {
                continue;
            }

            foreach (var file in new DirectoryInfo(full).EnumerateFiles())
            {
                var other = directory + "/" + file.Name;
                if (other == path || !IsContentPath(other) || PathGuard.IsLink(file))
                {
                    continue;
                }

                var (otherLanguage, otherNeutral, _) = languages.Locate(collection, other);
                if (otherLanguage == language && otherNeutral == neutral)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The current snapshot; the route index takes the parsed files of unreadable files from it.</summary>
    internal ContentIndex Index => _index;

    /// <summary>Releases the write lock.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Scans the content root again and swaps the snapshot. A failed rebuild keeps the old snapshot and logs the
    /// failure. Used by the file watcher (WP-112).
    /// </summary>
    /// <returns><see langword="true"/> when the new snapshot was applied.</returns>
    internal bool Rebuild()
    {
        _gate.Wait();
        try
        {
            return TryApplyRebuild();
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    // Rebuild is split into small methods on purpose: as one method it failed with InvalidProgramException under
    // coverage instrumentation (issue #688).
    private bool TryApplyRebuild()
    {
        try
        {
            ApplyRebuild();
            return true;
        }
        catch (Exception ex) when (IsRebuildFailure(ex))
        {
            LogRebuildFailed(_logger, ex);
            return false;
        }
    }

    private void ApplyRebuild()
    {
        var next = ContentIndex.Build(_guard, _configuration.Current, _parallelism, _index, _reserved, _contentTypes);
        _index = next;
        LogDiagnostics(next);
        ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.ContentOwner, next.Diagnostics);
        ContentDiagnosticReporter.Rebuilt(_sink, _logger);
    }

    private void LogDiagnostics(ContentIndex index)
    {
        foreach (var d in index.Diagnostics)
        {
            LogDiagnostic(_logger, d.Code, d.Path, d.Line, d.Column, d.Message);
        }
    }

    private static bool IsRebuildFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or InvalidOperationException or AggregateException;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Content problem {Code} in '{Path}' (line {Line}, column {Column}): {Reason}"
    )]
    private static partial void LogDiagnosticCore(
        ILogger logger,
        string code,
        string path,
        int? line,
        int? column,
        string reason
    );

    // Paths and messages come from file names and file content: plain data, cleaned and limited before they are logged.
    private static void LogDiagnostic(
        ILogger logger,
        string code,
        string path,
        int? line,
        int? column,
        string reason
    ) =>
        LogDiagnosticCore(
            logger,
            ContentDiagnosticText.Clean(code),
            ContentDiagnosticText.Clean(path),
            line,
            column,
            ContentDiagnosticText.Clean(reason)
        );

    [LoggerMessage(Level = LogLevel.Error, Message = "Rebuilding the content index failed, keeping the old index.")]
    private static partial void LogRebuildFailed(ILogger logger, Exception exception);

    // Only lowercase .md files outside hidden folders are content.
    private static bool IsContentPath(string path) =>
        path.EndsWith(".md", StringComparison.Ordinal)
        && path[0] != '.'
        && !path.Contains("/.", StringComparison.Ordinal);

    private static void RequireContentPath(string path)
    {
        if (!IsContentPath(path))
        {
            throw new InvalidContentPathException(path, "Only .md files outside hidden folders are content.");
        }
    }

    // The overview rules of the page lookup: see ContentQuery. Section files (names starting with '_') never count.
    internal static bool InFolder(string path, string folder, CollectionDefinition collection)
    {
        var slash = path.LastIndexOf('/', StringComparison.Ordinal);
        var name = path[(slash + 1)..];
        if (name.StartsWith('_', StringComparison.Ordinal) || !name.EndsWith(".md", StringComparison.Ordinal))
        {
            return false;
        }

        if (collection.UrlPattern.Value.Contains("{slug}", StringComparison.Ordinal))
        {
            return folder == collection.Folder;
        }

        var directory = path[..slash];
        if (directory == folder)
        {
            return true;
        }

        var parent = directory.LastIndexOf('/', StringComparison.Ordinal);
        return name == "index.md" && parent >= 0 && directory[..parent] == folder;
    }

    private CollectionDefinition? CollectionOf(string path)
    {
        var configuration = _configuration.Current;
        return new FileLanguages(configuration).CollectionOf(configuration.Collections, path);
    }

    private static FrontMatterDocument ToDocument(ContentItem item)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (item.Id.Value != ContentIndex.DeriveId(item.Path.Value))
        {
            values["id"] = item.Id.Value.ToString();
        }

        values["title"] = item.Title;
        if (item.Date is { } date)
        {
            values["date"] = date;
        }

        if (item.Order is { } order)
        {
            values["order"] = order;
        }

        if (item.Draft)
        {
            values["draft"] = true;
        }

        // The owner is written only from OwnerId; a metadata entry of that name is dropped.
        if (item.OwnerId is not null)
        {
            values[ContentIndex.OwnerKey] = item.OwnerId;
        }

        var metadata = item
            .Metadata.Where(p =>
                p.Key is not ("id" or "title" or "date" or "order" or "draft" or ContentIndex.OwnerKey)
            )
            .ToList();
        foreach (var (key, value) in metadata)
        {
            values[key] = value;
        }

        return new(
            null,
            item.Title,
            item.Date,
            item.Order,
            item.Draft,
            values,
            metadata.ToDictionary(p => p.Key, p => p.Value),
            item.Body
        );
    }

    internal static IEnumerable<ContentItem> Sort(List<ContentItem> items, ContentSort sort)
    {
        var descending = sort.Direction == SortDirection.Descending;

        // Items without a value for the sort field come last in both directions.
        var withValue = items.Where(i => HasValue(i, sort.Field));
        var withoutValue = items
            .Where(i => !HasValue(i, sort.Field))
            .OrderBy(i => i.Path.Value, StringComparer.Ordinal);

        var ordered = (sort.Field, descending) switch
        {
            (ContentSortField.Order, false) => withValue.OrderBy(i => i.Order),
            (ContentSortField.Order, true) => withValue.OrderByDescending(i => i.Order),
            (ContentSortField.Date, false) => withValue.OrderBy(i => i.Date),
            (ContentSortField.Date, true) => withValue.OrderByDescending(i => i.Date),
            (_, false) => withValue.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            (_, true) => withValue.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase),
        };

        return ordered.ThenBy(i => i.Path.Value, StringComparer.Ordinal).Concat(withoutValue);
    }

    private static bool HasValue(ContentItem item, ContentSortField field) =>
        field switch
        {
            ContentSortField.Order => item.Order is not null,
            ContentSortField.Date => item.Date is not null,
            _ => true,
        };
}
