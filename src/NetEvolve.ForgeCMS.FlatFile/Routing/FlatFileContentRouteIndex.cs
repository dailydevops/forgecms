namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Localization;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>
/// <see cref="IContentRouteIndex"/> over the content root. The route table is built with
/// <see cref="ContentIndexBuilder"/> for every collection; resolving a path is an ordinal dictionary lookup, so a
/// request path never reaches the file system. Problems in single files are reported by
/// <see cref="FlatFileContentStore"/>, which scans the same files; this index only reports the collisions between
/// collections.
/// </summary>
public sealed partial class FlatFileContentRouteIndex : IContentRouteIndex
{
    // The most page-local files of one page whose moved addresses a prospective check compares.
    private const int MaxProspectiveFiles = 256;

    private readonly PathGuard _guard;
    private readonly ISiteConfigurationProvider _configuration;
    private readonly int _parallelism;
    private readonly ILogger<FlatFileContentRouteIndex> _logger;
    private readonly FlatFileContentStore? _store;
    private readonly IContentDiagnosticsSink? _sink;
    private readonly ReservedPrefixSet? _reserved;
    private readonly ContentTypeRegistry? _contentTypes;
    private readonly FlatFileMeters? _meters;
    private readonly FlatFileActivities? _activities;
    private IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)> _parsed =
        new Dictionary<string, (FrontMatterDocument, string)>();
    private volatile RouteTable _table = RouteTable.Empty;

    // The instant publishAt is evaluated against; null until the first evaluation, so scheduled pages are hidden.
    private readonly object _gate = new();
    private DateTimeOffset? _now;
    private Dictionary<string, (ContentId Id, bool IsDraft)> _announced = [];

    /// <summary>Initializes a new instance of the <see cref="FlatFileContentRouteIndex"/> class and builds the route table.</summary>
    /// <param name="guard">The path guard of the content root.</param>
    /// <param name="configuration">The site configuration that defines the collections.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    public FlatFileContentRouteIndex(
        PathGuard guard,
        ISiteConfigurationProvider configuration,
        IOptions<FlatFileOptions> options,
        ILogger<FlatFileContentRouteIndex> logger
    )
        : this(guard, configuration, options, logger, null) { }

    // The store is the one source of truth for the parsed files, so an item saved through it keeps its route while its file is unreadable.
    internal FlatFileContentRouteIndex(
        PathGuard guard,
        ISiteConfigurationProvider configuration,
        IOptions<FlatFileOptions> options,
        ILogger<FlatFileContentRouteIndex> logger,
        FlatFileContentStore? store,
        IContentDiagnosticsSink? sink = null,
        ReservedPrefixSet? reserved = null,
        FlatFileMeters? meters = null,
        FlatFileActivities? activities = null,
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
        _store = store;
        _sink = sink;
        _reserved = reserved;
        _meters = meters;
        _activities = activities;
        _contentTypes = contentTypes;
        _ = Rebuild();
        _announced = _table.Scheduled;
    }

    /// <inheritdoc/>
    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(requestPath);

        return ValueTask.FromResult(_table.Routes.GetValueOrDefault(requestPath) ?? RouteNotFound.Instance);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Aliases);
    }

    /// <inheritdoc/>
    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Addresses.GetValueOrDefault(path.Value));
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(collection);

        return ValueTask.FromResult(_table.Default.Overviews.GetValueOrDefault(collection));
    }

    // The table of a language by its tag (ordinal). A site without a language list has one language: the one of the
    // configuration.
    private LanguageTable? TableFor(string language)
    {
        var table = _table;
        return table.Languages.Active
                ? table.Tables.FirstOrDefault(t => string.Equals(t.Language!.Tag, language, StringComparison.Ordinal))
            : string.Equals(language, _configuration.Current.Language, StringComparison.Ordinal) ? table.Default
            : null;
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetLocalizedOverviewAddressAsync(string collection, string language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(language);

        return ValueTask.FromResult(TableFor(language)?.Overviews.GetValueOrDefault(collection));
    }

    /// <inheritdoc/>
    public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
        string collection,
        string language,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);

        return ValueTask.FromResult(Listed(TableFor(language), collection, folder, sort, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(slug);
        if (TableFor(language) is { } table)
        {
            return ValueTask.FromResult(table.Terms.Listing(kind, slug, page, pageSize));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);
        return ValueTask.FromResult<TermListing?>(null);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
        TermKind kind,
        string language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);

        return ValueTask.FromResult(TableFor(language)?.Terms.Terms(kind) ?? []);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: one dictionary lookup for the page and one per language; no file is read.
    /// </remarks>
    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(address);

        var table = _table;
        if (_table.Routes.GetValueOrDefault(address) is not PageRoute page)
        {
            return ValueTask.FromResult<IReadOnlyList<LanguageVersion>>([]);
        }

        if (!table.Languages.Active)
        {
            return ValueTask.FromResult<IReadOnlyList<LanguageVersion>>([
                new(_configuration.Current.Language, address, page.IsDraft),
            ]);
        }

        var versions = new List<LanguageVersion>();
        if (table.Neutral.TryGetValue(page.Path.Value, out var neutral))
        {
            foreach (var language in table.Tables)
            {
                if (language.ByNeutral.TryGetValue(neutral, out var found))
                {
                    versions.Add(new(language.Language!.Tag, found.Address, found.IsDraft));
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<LanguageVersion>>(versions);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: the listed items of every collection are kept from the build, so a call reads no file. It filters the
    /// items of the collection by folder and sorts them with the sort of the store: O(n) for the filter and O(n log n)
    /// for the sort over the listed items of one collection, the same work as <c>QueryAsync</c> of the flat-file store.
    /// </remarks>
    public ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(Listed(_table.Default, collection, folder, sort, page, pageSize));
    }

    private ListedItems Listed(
        LanguageTable? table,
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize
    )
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);

        if (table is null || !table.Listed.TryGetValue(collection, out var items))
        {
            return new ListedItems([], 0);
        }

        var definition = folder is null
            ? null
            : _configuration.Current.Collections.FirstOrDefault(c => c.Name == collection);
        var matches = items
            .Where(i =>
                folder is not { } f
                || (
                    definition is not null
                    && FlatFileContentStore.InFolder(
                        table.Neutral.GetValueOrDefault(i.Path.Value, i.Path.Value),
                        f.Value,
                        definition
                    )
                )
            )
            .ToList();
        var skip = (long)(page - 1) * pageSize;
        var paths =
            skip >= matches.Count
                ? []
                : FlatFileContentStore
                    .Sort(matches, sort ?? new ContentSort(ContentSortField.Order, SortDirection.Ascending))
                    .Skip((int)skip)
                    .Take(pageSize)
                    .Select(i => i.Path)
                    .ToList();
        return new ListedItems(paths, matches.Count);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: the term map is built with the route table from the listed items, so a call reads no file; the items of a
    /// term are kept in their final order, a page is a slice.
    /// </remarks>
    public ValueTask<TermListing?> GetTermItemsAsync(
        TermKind kind,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Default.Terms.Listing(kind, slug, page, pageSize));
    }

    /// <inheritdoc/>
    /// <remarks>Cost: the author map is built with the route table; a call reads no file.</remarks>
    public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(id);

        return ValueTask.FromResult(_table.Default.Authors.Listing(id, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Default.Authors.Authors());
    }

    /// <inheritdoc/>
    public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
        string language,
        string id,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(id);
        if (TableFor(language) is { } table)
        {
            return ValueTask.FromResult(table.Authors.Listing(id, page, pageSize));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);
        return ValueTask.FromResult<AuthorListing?>(null);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);

        return ValueTask.FromResult(TableFor(language)?.Authors.Authors() ?? []);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Default.Terms.Terms(kind));
    }

    /// <inheritdoc/>
    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(permalink);

        var (table, language, _) = Place(path);
        var languages = _table.Languages;
        if (languages.Active && language == languages.Default && languages.OtherPrefix(permalink) is { } other)
        {
            return ValueTask.FromResult(
                new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.LanguagePrefixCollision,
                    $"The address '{permalink}' starts with the language prefix '{other.Prefix}'."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("file", path.Value),
                        ("address", permalink),
                        ("prefix", other.Prefix)
                    ),
                }
            );
        }

        if (PermalinkRules.CheckKey(permalink, _reserved) is { } reason)
        {
            return ValueTask.FromResult(
                new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.InvalidPermalink,
                    $"The permalink is invalid: {PermalinkRules.ReasonText(reason)}."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("reason", reason)),
                }
            );
        }

        return ValueTask.FromResult(
            IsTaken(table, path, PermalinkRules.Normalize(permalink))
                ? new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.PermalinkCollision,
                    "Another item already has this address."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "draft"),
                        ("address", languages.Prefixed(language, PermalinkRules.Normalize(permalink)))
                    ),
                }
                : PermalinkValidation.Valid
        );
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(
            Prospect(path, permalink) is var (page, _, language, neutral)
                ? _table.Languages.Prefixed(language, CanonicalForms.OfPage(neutral, page.Permalink ?? page.Route))
                : null
        );
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        var collisions = new List<AddressCollision>();
        if (Prospect(path, permalink) is var (page, table, language, neutral))
        {
            string Shown(string address) => _table.Languages.Prefixed(language, address);
            var derivedTaken = page.Permalink != page.Route && IsTaken(table, path, page.Route);
            if (derivedTaken)
            {
                collisions.Add(
                    new(
                        Shown(page.Route),
                        ContentDiagnosticCodes.DuplicateRoute,
                        "Another item already has the address of this page; it would not be served."
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("address", Shown(page.Route))),
                    }
                );
            }

            // A page whose permalink or derived address is contested moves nothing, so its files claim nothing new.
            if (MovedFileNames(table, path, neutral, page) is var (moved, names))
            {
                foreach (var name in names)
                {
                    var address = PermalinkRules.MovedAddress(moved, name);
                    if (PermalinkRules.Check(address, _reserved) is null && IsTaken(table, path, address))
                    {
                        collisions.Add(
                            new(
                                Shown(address),
                                ContentDiagnosticCodes.PermalinkCollision,
                                $"The page-local file '{name}' would get the address '{Shown(address)}', which another item already has; it would not be served."
                            )
                            {
                                Arguments = ContentDiagnosticArguments.Of(
                                    ("kind", "draftFile"),
                                    ("file", name),
                                    ("address", Shown(address))
                                ),
                            }
                        );
                    }
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<AddressCollision>>(collisions);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        var unmoved = new List<UnmovedFile>();
        if (
            Prospect(path, permalink) is var (page, table, _, neutral)
            && MovedFileNames(table, path, neutral, page) is var (moved, names)
        )
        {
            // The same rule as indexing: a moved address that fails the permalink check is not moved.
            foreach (var name in names)
            {
                if (PermalinkRules.CheckKey(PermalinkRules.MovedAddress(moved, name), _reserved) is { } reason)
                {
                    unmoved.Add(new(name, PermalinkRules.ReasonText(reason)) { ReasonCode = reason });
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<UnmovedFile>>(unmoved);
    }

    // The page-local files that follow the permalink of an index.md page, with the permalink they follow: only when the
    // permalink is valid, moves the page and neither it nor the derived address is contested (a page that is not moved
    // moves nothing). At most MaxProspectiveFiles names are returned. The permalink is language-relative, the path
    // is the language-neutral one.
    private static (string Permalink, IEnumerable<string> Names)? MovedFileNames(
        LanguageTable table,
        ContentPath path,
        string neutral,
        LookupEntry page
    ) =>
        page.Permalink is { } moved
        && moved != page.Route
        && !IsTaken(table, path, page.Route)
        && !IsTaken(table, path, moved)
        && table.Files.TryGetValue(DirOf(neutral), out var names)
        && neutral.EndsWith("/index.md", StringComparison.Ordinal)
            ? (moved, names.Take(MaxProspectiveFiles))
            : null;

    // Whether an item other than the given one claims the address (before or through a permalink), served or not.
    // The address is language-relative; files of other languages never claim it.
    private static bool IsTaken(LanguageTable table, ContentPath path, string address) =>
        table.Claimed.TryGetValue(address, out var files) && files.Any(f => f != path.Value);

    // The language table, the language and the collection of a path; a path outside every collection is placed in the
    // default language.
    private (
        LanguageTable Table,
        SiteLanguage? Language,
        (CollectionDefinition Collection, string Neutral)? Located
    ) Place(ContentPath path)
    {
        var table = _table;
        var languages = table.Languages;
        if (!languages.Active)
        {
            return (table.Default, null, null);
        }

        var collections = _configuration.Current.Collections;
        if (languages.CollectionOf(collections, path.Value) is { } collection)
        {
            var (language, neutral, ignored) = languages.Locate(collection, path.Value);
            if (!ignored)
            {
                return (table.Tables.First(t => t.Language == language), language, (collection, neutral));
            }
        }

        return (table.Default, languages.Default, null);
    }

    // The rules are those of indexing: the lookup builder derives the route and judges the permalink for a collection
    // that holds just this one file. Nothing is read, stored or indexed. The page is in language-neutral terms; the
    // permalink of the default language that starts with the prefix of another language is ignored, as at indexing.
    private (LookupEntry Page, LanguageTable Table, SiteLanguage? Language, string Neutral)? Prospect(
        ContentPath path,
        string? permalink
    )
    {
        if (!path.Value.EndsWith(".md", StringComparison.Ordinal))
        {
            return null;
        }

        var languages = _table.Languages;
        var (table, language, located) = Place(path);
        foreach (var collection in _configuration.Current.Collections)
        {
            var prefix = collection.Folder + "/";
            var neutral = path.Value;
            if (languages.Active)
            {
                if (located is not var (found, plain) || found != collection)
                {
                    continue;
                }

                neutral = plain;
            }
            else if (!neutral.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (
                language == languages.Default
                && languages.Active
                && permalink is not null
                && languages.OtherPrefix(permalink) is not null
            )
            {
                permalink = null;
            }

            var front = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (permalink is not null)
            {
                front["permalink"] = permalink;
            }

            var page = ContentIndexBuilder
                .Build(collection, [new LookupFile(neutral[prefix.Length..], front)], _reserved)
                .Entries.FirstOrDefault(e => e.Kind == LookupEntryKind.Page);
            return page is null ? null : (page, table, language, neutral);
        }

        return null;
    }

    /// <summary>
    /// Scans the content root again and swaps the route table. A failed rebuild keeps the old table and logs the
    /// failure. Used by the file watcher (WP-112).
    /// </summary>
    /// <param name="at">
    /// The current instant that <c>publishAt</c> is evaluated against, or <see langword="null"/> to keep the instant
    /// of the last evaluation. The index reads no clock.
    /// </param>
    /// <returns><see langword="true"/> when the new table was applied.</returns>
    internal bool Rebuild(DateTimeOffset? at = null)
    {
        lock (_gate)
        {
            if (at is not null)
            {
                _now = at;
            }

            var started = _meters?.Begin() ?? 0;
            var activity = _activities?.BeginBuild();
            try
            {
                var kept = new Dictionary<string, (FrontMatterDocument, string)>(StringComparer.Ordinal);
                var found = new List<ContentDiagnostic>();
                _table = Build(kept, found);
                _parsed = kept;
                ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.RouteOwner, found);
                // The route table is current again: failed refreshes reported by the core are obsolete.
                ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.RefreshOwner, []);
                ContentDiagnosticReporter.Rebuilt(_sink, _logger);
                _meters?.End(started, true);
                _activities?.EndBuild(activity, true);
                return true;
            }
            catch (Exception ex)
                when (ex
                        is IOException
                            or UnauthorizedAccessException
                            or InvalidOperationException
                            or AggregateException
                )
            {
                LogRebuildFailed(_logger, ex);
                _meters?.End(started, false);
                _activities?.EndBuild(activity, false);
                return false;
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: a rebuild of the route table (the files are re-read only when their version changed). Changes are
    /// measured against the state the previous call returned, not against the table before this call, so a rebuild of
    /// the file watcher in between does not swallow a change. A failed rebuild throws, so the caller can retry.
    /// </remarks>
    public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (!Rebuild(at))
            {
                throw new InvalidOperationException("Rebuilding the route index failed; the old index is kept.");
            }

            var table = _table;
            var changed = table
                .Scheduled.Where(p =>
                    _announced.TryGetValue(p.Key, out var before) && before.IsDraft != p.Value.IsDraft
                )
                .Select(p => new ScheduledChange(p.Value.Id, new ContentPath(p.Key), !p.Value.IsDraft))
                .ToList();
            _announced = table.Scheduled;
            return ValueTask.FromResult(new ReEvaluation(changed, table.NextDue));
        }
    }

    /// <inheritdoc/>
    /// <remarks>Cost: a rebuild of the route table. A failed rebuild throws and keeps the old table.</remarks>
    public ValueTask RefreshAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Rebuild()
            ? ValueTask.CompletedTask
            : throw new InvalidOperationException("Rebuilding the route index failed; the old index is kept.");
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Route '{Route}' is claimed by several collections and is not served: {Files}."
    )]
    private static partial void LogCollision(ILogger logger, string route, string files);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Permalink '{Route}' is claimed by several files or equals another address and is not served: {Files}."
    )]
    private static partial void LogPermalinkCollision(ILogger logger, string route, string files);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Address '{Route}' of a moved page-local file is claimed by several files or equals another address and is not served: {Files}."
    )]
    private static partial void LogAddressCollision(ILogger logger, string route, string files);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "File '{File}' does not follow the permalink '{Permalink}' of its page and is not served: {Reason}."
    )]
    private static partial void LogAssetNotMoved(ILogger logger, string file, string permalink, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Alias '{Alias}' is claimed by several pages or equals an existing address and is not served as an alias: {Files}."
    )]
    private static partial void LogAliasCollision(ILogger logger, string alias, string files);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Aliases of '{File}' are ignored: the limit for the whole site is reached."
    )]
    private static partial void LogAliasIgnored(ILogger logger, string file);

    [LoggerMessage(Level = LogLevel.Error, Message = "Rebuilding the route index failed, keeping the old index.")]
    private static partial void LogRebuildFailed(ILogger logger, Exception exception);

    private static string Clean(string? value) => ContentDiagnosticText.Clean(value);

    // One entry for every file involved, so that each file shows the problem.
    private static void Report(
        List<ContentDiagnostic> found,
        string code,
        string message,
        IEnumerable<string> files,
        ContentDiagnosticArguments arguments
    )
    {
        foreach (var file in files)
        {
            found.Add(new(code, message, file) { Arguments = arguments });
        }
    }

    private static string DirOf(string path) => path[..path.LastIndexOf('/', StringComparison.Ordinal)];

    private RouteTable Build(Dictionary<string, (FrontMatterDocument, string)> kept, List<ContentDiagnostic> found)
    {
        var configuration = _configuration.Current;
        var languages = new FileLanguages(configuration);
        var inputs = configuration.Collections.Select(c => Scan(configuration, languages, c, kept)).ToList();

        // The profile folder is a collection that serves nothing: the files of a configured collection with that folder,
        // or of a built-in one when there is none. What the store would report for a configured one, this index reports
        // for the built-in one.
        var profiles = inputs.FirstOrDefault(i => i.Collection.Folder == AuthorMap.Folder);
        if (profiles is null)
        {
            profiles = Scan(configuration, languages, ProfileCollection, kept, found);
        }
        else
        {
            _ = inputs.Remove(profiles);
        }

        var tables = (languages.Active ? languages.Languages.Cast<SiteLanguage?>() : [null])
            .Select(l => BuildLanguage(configuration, languages, l, inputs, profiles, kept, found))
            .ToList();
        var main = languages.Active ? tables.First(t => t.Language == languages.Default) : tables[0];

        // The prefix of a language is its own: addresses of the default language below it were dropped, so the
        // tables are disjoint; the default language never overwrites another.
        var routes = new Dictionary<string, RouteResolution>(StringComparer.Ordinal);
        foreach (var table in tables.Where(t => t != main))
        {
            foreach (var (address, resolution) in table.Routes)
            {
                routes[address] = resolution;
            }
        }

        foreach (var (address, resolution) in main.Routes)
        {
            _ = routes.TryAdd(address, resolution);
        }

        var addresses = new Dictionary<string, ContentAddress>(StringComparer.Ordinal);
        var neutral = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            foreach (var (file, address) in table.Addresses)
            {
                addresses[file] = address;
            }

            foreach (var (file, plain) in table.Neutral)
            {
                neutral[file] = plain;
            }
        }

        var scheduled = new Dictionary<string, (ContentId Id, bool IsDraft)>(StringComparer.Ordinal);
        foreach (var (file, state) in tables.SelectMany(t => t.Scheduled))
        {
            scheduled[file] = state;
        }

        return new(
            languages,
            tables,
            main,
            routes,
            addresses,
            neutral,
            [.. tables.SelectMany(t => t.Aliases).OrderBy(a => a.Alias, StringComparer.Ordinal)],
            scheduled,
            tables.Select(t => t.NextDue).Where(d => d is not null).Min()
        );
    }

    // The files of one collection, read and parsed; every language shares them.
    private CollectionFiles Scan(
        SiteConfiguration configuration,
        FileLanguages languages,
        CollectionDefinition collection,
        Dictionary<string, (FrontMatterDocument, string)> kept,
        List<ContentDiagnostic>? report = null
    )
    {
        var empty = new CollectionFiles(collection, [], [], new(StringComparer.Ordinal));
        string folder;
        try
        {
            folder = _guard.Resolve(collection.Folder);
        }
        catch (InvalidContentPathException)
        {
            return empty;
        }

        if (!Directory.Exists(folder) && !languages.HasLanguageFolder(_guard, collection))
        {
            return empty;
        }

        var ignored = new ConcurrentBag<ContentDiagnostic>();
        var (pages, assets) = languages.Scan(_guard, configuration, collection, true, ignored);
        var parsed = new ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)>(
            StringComparer.Ordinal
        );
        _ = Parallel.ForEach(pages, new ParallelOptions { MaxDegreeOfParallelism = _parallelism }, page =>
            ContentIndex.Read(
                _guard,
                page.Real,
                parsed,
                ignored,
                _store?.Index.Parsed ?? _parsed,
                _contentTypes,
                collection.Name
            )
        );

        foreach (var (path, (document, version)) in parsed)
        {
            kept[path] = (ContentIndex.Retain(path, document), version);
        }

        report?.AddRange(ignored.OrderBy(d => d.Path, StringComparer.Ordinal));
        return new(collection, pages, assets, parsed);
    }

    // The route table of one language (the only one of a site without a language list). Every path inside is
    // language-neutral where the rules look at its form (index.md, folders) and real where a file is named.
    private LanguageTable BuildLanguage(
        SiteConfiguration configuration,
        FileLanguages languages,
        SiteLanguage? language,
        List<CollectionFiles> inputs,
        CollectionFiles profileInput,
        Dictionary<string, (FrontMatterDocument, string)> kept,
        List<ContentDiagnostic> found
    )
    {
        var claims = new List<Claim>();
        foreach (var input in inputs)
        {
            claims.AddRange(Claims(languages, language, input, found));
        }

        var neutral = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var claim in claims)
        {
            neutral[claim.File] = claim.Neutral;
        }

        var routes = new Dictionary<string, RouteResolution>(StringComparer.Ordinal);
        var addresses = new Dictionary<string, ContentAddress>(StringComparer.Ordinal);
        foreach (var group in claims.GroupBy(c => c.Route, StringComparer.Ordinal))
        {
            if (group.Count() == 1)
            {
                var claim = group.First();
                routes[group.Key] = claim.Result;
                if (claim.Result is PageRoute page)
                {
                    addresses[claim.File] = new(group.Key, page.IsDraft);
                }
            }
            else
            {
                var files = string.Join(", ", group.Select(c => c.File).Order(StringComparer.Ordinal));
                LogCollision(_logger, Clean(group.Key), Clean(files));
                Report(
                    found,
                    ContentDiagnosticCodes.DuplicateRoute,
                    $"Route '{group.Key}' is claimed by several collections and is not served: {files}.",
                    group.Select(c => c.File),
                    ContentDiagnosticArguments.Of(("kind", "collections"), ("route", group.Key), ("files", files))
                );
            }
        }

        // The page-local files that are served at their derived address, per folder: what a moved page takes along.
        var filesByFolder = claims
            .Where(c => c.Entry.Kind == LookupEntryKind.PageAsset && Served(routes, c))
            .ToLookup(c => DirOf(c.Neutral), StringComparer.Ordinal);
        var fileMoves = ApplyPermalinks(claims, filesByFolder, routes, addresses, found);

        // Every address a file claims before and through its permalink, whether or not it is served: what a new
        // permalink may not take. The moved page-local files of a page claim <permalink>/<file> for that page.
        var claimed = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var claim in claims)
        {
            foreach (var address in claim.Entry.Permalink is { } p ? [claim.Route, p] : new[] { claim.Route })
            {
                if (!claimed.TryGetValue(address, out var files))
                {
                    claimed[address] = files = [];
                }

                files.Add(claim.File);
            }
        }

        foreach (var (page, _, target) in fileMoves)
        {
            if (!claimed.TryGetValue(target, out var files))
            {
                claimed[target] = files = [];
            }

            files.Add(page.File);
        }

        var aliasList = ApplyAliases(claims, routes, addresses, claimed, found);

        // The publicly listed items per collection, with the fields the sort needs: what GetListedItemsAsync pages over.
        var listed = new Dictionary<string, List<ContentItem>>(StringComparer.Ordinal);
        var termSources = new List<TermSource>();
        foreach (var claim in claims)
        {
            if (claim.Result is PageRoute page && addresses.TryGetValue(claim.File, out var a) && !a.IsDraft)
            {
                var (document, version) = kept[claim.File];
                if (!listed.TryGetValue(page.Collection, out var items))
                {
                    listed[page.Collection] = items = [];
                }

                var item = ContentIndex.ToItem(
                    claim.File,
                    page.Collection,
                    document,
                    version,
                    false,
                    claim.Entry.Title,
                    language?.Tag
                );
                items.Add(item);

                // The same visible set as the overviews, never a second rule.
                termSources.Add(new TermSource(item.Path, item.Title, item.Date, document.Values));
            }
        }

        // The pages that wait for, or have passed, their publishAt, and the earliest instant that is still ahead.
        var scheduled = new Dictionary<string, (ContentId Id, bool IsDraft)>(StringComparer.Ordinal);
        DateTimeOffset? nextDue = null;
        foreach (var claim in claims)
        {
            if (claim.Result is PageRoute scheduledPage && claim.Entry.PublishAt is { } due)
            {
                scheduled[claim.File] = (scheduledPage.Id, scheduledPage.IsDraft);
                if (_now is { } now && due > now && (nextDue is not { } earliest || due < earliest))
                {
                    nextDue = due;
                }
            }
        }

        var served = CanonicalForms.Routes(routes, path => neutral.GetValueOrDefault(path, path));
        var terms = TermMap.Build(termSources);
        AddTermRoutes(served, claimed, terms, found);
        var ownProfiles = ProfileSources(languages, language, profileInput, kept);
        var otherLanguage = languages.Active && language != languages.Default;
        var authors = AuthorMap.Build(
            ownProfiles,
            otherLanguage ? ProfileSources(languages, languages.Default, profileInput, kept) : [],
            termSources
        );
        if (otherLanguage)
        {
            // A language serves an author only with a visible post or an own valid profile; the default profile is just the fallback.
            var own = AuthorMap
                .Build(ownProfiles, [], [])
                .Authors()
                .Select(x => x.Id)
                .ToHashSet(StringComparer.Ordinal);
            authors.Remove([.. authors.Authors().Where(x => x.Count == 0 && !own.Contains(x.Id)).Select(x => x.Id)]);
        }

        AddAuthorRoutes(served, claimed, authors, found);

        var canonical = addresses.ToDictionary(
            a => a.Key,
            a => new ContentAddress(
                languages.Prefixed(language, CanonicalForms.OfPage(neutral[a.Key], a.Value.Address)),
                a.Value.IsDraft
            ),
            StringComparer.Ordinal
        );
        return new(
            language,
            Localize(languages, language, served),
            canonical,
            configuration.Collections.ToDictionary(
                c => c.Name,
                c => languages.Prefixed(language, CanonicalForms.Slash(ContentIndexBuilder.RootRoute(c))),
                StringComparer.Ordinal
            ),
            claimed,
            filesByFolder.ToDictionary(
                g => g.Key,
                g => g.Select(c => c.Entry.Title).Order(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal
            ),
            listed,
            [
                .. aliasList.Select(a =>
                    a with
                    {
                        Alias = languages.Prefixed(language, a.Alias),
                        Target = languages.Prefixed(language, a.Target),
                    }
                ),
            ],
            terms,
            authors,
            neutral,
            canonical
                .Where(c => neutral.ContainsKey(c.Key))
                .ToDictionary(c => neutral[c.Key], c => c.Value, StringComparer.Ordinal),
            scheduled,
            nextDue
        );
    }

    // The table of a language with its prefix: the language is named on every route, redirects keep to the language,
    // and the root of a language without a trailing slash redirects to the one with it.
    private static Dictionary<string, RouteResolution> Localize(
        FileLanguages languages,
        SiteLanguage? language,
        Dictionary<string, RouteResolution> served
    )
    {
        if (language is null)
        {
            return served;
        }

        var result = new Dictionary<string, RouteResolution>(served.Count, StringComparer.Ordinal);
        foreach (var (address, resolution) in served)
        {
            result[languages.Prefixed(language, address)] = resolution switch
            {
                PageRoute p => p with { Language = language.Tag },
                SectionOverviewRoute o => o with { Language = language.Tag },
                PageAssetRoute a => a with { Language = language.Tag },
                TermRoute t => t with { Language = language.Tag },
                TermOverviewRoute t => t with { Language = language.Tag },
                AuthorRoute a => a with { Language = language.Tag },
                AuthorOverviewRoute a => a with { Language = language.Tag },
                RouteRedirect r => r with { Target = languages.Prefixed(language, r.Target) },
                _ => resolution,
            };
        }

        var root = languages.Prefixed(language, "/");
        if (language != languages.Default && result.ContainsKey(root))
        {
            result[root.TrimEnd('/')] = new RouteRedirect(root, false);
        }

        return result;
    }

    // An address of the default language below the prefix of another language belongs to that language: a page with
    // such a derived address is not served (and neither is what hangs on it), a permalink or an alias of that form is
    // ignored and the page stays at its derived address.
    private static List<LookupEntry> WithoutForeignPrefixes(
        FileLanguages languages,
        IEnumerable<LookupEntry> entries,
        Func<string, string> real,
        List<ContentDiagnostic> found
    )
    {
        void Collision(string file, string address, SiteLanguage other) =>
            found.Add(
                new(
                    ContentDiagnosticCodes.LanguagePrefixCollision,
                    $"The address '{address}' of '{file}' starts with the language prefix '{other.Prefix}' and is not served in the default language.",
                    file
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("file", file),
                        ("address", address),
                        ("prefix", other.Prefix)
                    ),
                }
            );

        var kept = new List<LookupEntry>();
        foreach (var entry in entries)
        {
            var file = real(entry.Path.Value);
            if (languages.OtherPrefix(entry.Route) is { } own)
            {
                if (entry.Kind == LookupEntryKind.Page)
                {
                    Collision(file, entry.Route, own);
                }

                continue;
            }

            var current = entry;
            if (entry.Permalink is { } permalink && languages.OtherPrefix(permalink) is { } byPermalink)
            {
                Collision(file, permalink, byPermalink);
                current = current with { Permalink = null };
            }

            if (entry.Aliases is { Count: > 0 } aliases)
            {
                var usable = new List<string>();
                foreach (var alias in aliases)
                {
                    if (languages.OtherPrefix(alias) is { } byAlias)
                    {
                        Collision(file, alias, byAlias);
                    }
                    else
                    {
                        usable.Add(alias);
                    }
                }

                current = current with { Aliases = usable };
            }

            kept.Add(current);
        }

        return kept;
    }

    private sealed record Claim(string Route, RouteResolution Result, string File, LookupEntry Entry, string Neutral);

    private sealed record CollectionFiles(
        CollectionDefinition Collection,
        List<ScannedFile> Pages,
        List<ScannedFile> Assets,
        ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)> Parsed
    );

    // Everything the index knows about one language. Addresses, overviews and aliases carry the language prefix;
    // Claimed, Files and Listed work with language-relative addresses and neutral folders, as the permalink rules do.
    private sealed record LanguageTable(
        SiteLanguage? Language,
        Dictionary<string, RouteResolution> Routes,
        Dictionary<string, ContentAddress> Addresses,
        Dictionary<string, string> Overviews,
        Dictionary<string, List<string>> Claimed,
        Dictionary<string, string[]> Files,
        Dictionary<string, List<ContentItem>> Listed,
        IReadOnlyList<AliasRoute> Aliases,
        TermMap Terms,
        AuthorMap Authors,
        Dictionary<string, string> Neutral,
        Dictionary<string, ContentAddress> ByNeutral,
        Dictionary<string, (ContentId Id, bool IsDraft)> Scheduled,
        DateTimeOffset? NextDue
    )
    {
        internal static LanguageTable Empty { get; } =
            new(null, [], [], [], [], [], [], [], TermMap.Empty, AuthorMap.Empty, [], [], [], null);
    }

    private sealed record RouteTable(
        FileLanguages Languages,
        IReadOnlyList<LanguageTable> Tables,
        LanguageTable Default,
        Dictionary<string, RouteResolution> Routes,
        Dictionary<string, ContentAddress> Addresses,
        Dictionary<string, string> Neutral,
        IReadOnlyList<AliasRoute> Aliases,
        Dictionary<string, (ContentId Id, bool IsDraft)> Scheduled,
        DateTimeOffset? NextDue
    )
    {
        internal static RouteTable Empty { get; } =
            new(FileLanguages.Single, [LanguageTable.Empty], LanguageTable.Empty, [], [], [], [], [], null);
    }

    private List<Claim> Claims(
        FileLanguages languages,
        SiteLanguage? language,
        CollectionFiles input,
        List<ContentDiagnostic> found
    )
    {
        var collection = input.Collection;
        var parsed = input.Parsed;
        var pages = input.Pages.Where(p => p.Language == language && parsed.ContainsKey(p.Real)).ToList();
        var specific = input.Assets.Where(a => a.InLanguageFolder && a.Language == language).ToList();
        var specificNeutral = specific.Select(a => a.Neutral).ToHashSet(StringComparer.Ordinal);
        var assets = specific
            .Concat(input.Assets.Where(a => !a.InLanguageFolder && !specificNeutral.Contains(a.Neutral)))
            .ToList();

        var real = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in pages.Concat(assets))
        {
            real[file.Neutral] = file.Real;
        }

        string Real(string neutral) => real.GetValueOrDefault(neutral, neutral);

        var prefix = collection.Folder + "/";
        var lookup = pages
            .Select(p => new LookupFile(
                p.Neutral[prefix.Length..],
                parsed[p.Real].Document.Values,
                p.Neutral.EndsWith("/_index.md", StringComparison.Ordinal) ? parsed[p.Real].Document.Body : string.Empty
            ))
            .Concat(assets.Select(a => new LookupFile(a.Neutral[prefix.Length..])));
        var entries = ContentIndexBuilder.Build(collection, lookup, _reserved, _now).Entries;
        if (languages.Active && language == languages.Default)
        {
            entries = WithoutForeignPrefixes(languages, entries, Real, found);
        }

        // An asset is a draft when the index.md page beside it is.
        var draftFolders = entries
            .Where(e =>
                e.Kind == LookupEntryKind.Page
                && e.IsDraft
                && e.Path.Value.EndsWith("/index.md", StringComparison.Ordinal)
            )
            .Select(e => DirOf(e.Path.Value))
            .ToHashSet(StringComparer.Ordinal);

        return
        [
            .. entries.Select(e => new Claim(
                e.Route,
                ToResolution(collection, e, parsed, draftFolders, Real),
                Real(e.Path.Value),
                e,
                e.Path.Value
            )),
        ];
    }

    // The entry has language-neutral paths; the route names the real files, except for the folder of an overview.
    private static RouteResolution ToResolution(
        CollectionDefinition collection,
        LookupEntry entry,
        ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)> parsed,
        HashSet<string> draftFolders,
        Func<string, string> real
    )
    {
        var path = entry.Path.Value;
        var section = entry.Section is null
            ? null
            : new RouteSection(
                new ContentPath(real(entry.Section.Path.Value)),
                entry.Section.FrontMatter,
                entry.Section.Body
            );
        switch (entry.Kind)
        {
            case LookupEntryKind.Page:
                return new PageRoute(
                    new ContentPath(real(path)),
                    new ContentId(parsed[real(path)].Document.Id ?? ContentIndex.DeriveId(real(path))),
                    collection.Name,
                    entry.Metadata,
                    entry.IsDraft,
                    section
                );
            case LookupEntryKind.PageAsset:
                return new PageAssetRoute(new AssetPath(real(path)), draftFolders.Contains(DirOf(path)));
            default:
                // The overview of a section file is named by that file; an automatic overview by its folder.
                var folder = path.EndsWith("/_index.md", StringComparison.Ordinal) ? DirOf(path) : path;
                return new SectionOverviewRoute(collection.Name, new ContentPath(folder), entry.Title, section);
        }
    }

    // The term addresses are served unless real content lies there (it wins); the term is then dropped from the map
    // too, so that no listing or overview mentions a page that is not served.
    private void AddTermRoutes(
        Dictionary<string, RouteResolution> served,
        Dictionary<string, List<string>> claimed,
        TermMap terms,
        List<ContentDiagnostic> found
    )
    {
        foreach (var warning in terms.Warnings)
        {
            LogTermWarning(_logger, warning.Code, Clean(warning.Message), Clean(warning.File));
            found.Add(new(warning.Code, warning.Message, warning.File) { Arguments = warning.Arguments });
        }

        foreach (var kind in new[] { TermKind.Tag, TermKind.Category })
        {
            var dropped = new List<string>();
            foreach (var term in terms.Terms(kind))
            {
                var address = TermAddresses.Term(kind, term.Slug);
                if (IsTaken(served, claimed, address, found))
                {
                    dropped.Add(term.Slug);
                }
                else
                {
                    Serve(served, address, new TermRoute(kind, term.Slug, term.Name));
                }
            }

            terms.Remove(kind, dropped);
            var overview = TermAddresses.Overview(kind);
            if (terms.Terms(kind).Count > 0 && !IsTaken(served, claimed, overview, found))
            {
                Serve(served, overview, new TermOverviewRoute(kind));
            }
        }
    }

    // The built-in profile collection: its files are profiles, never pages.
    private static CollectionDefinition ProfileCollection { get; } =
        new("authors", AuthorMap.Folder, new UrlPattern("/{slug}"), null, "PageLayout");

    // The visible profile files of a language: published, directly in the profile folder, one language by the file rules.
    private List<AuthorSource> ProfileSources(
        FileLanguages languages,
        SiteLanguage? language,
        CollectionFiles input,
        Dictionary<string, (FrontMatterDocument, string)> kept
    )
    {
        var prefix = AuthorMap.Folder + "/";
        var sources = new List<AuthorSource>();
        foreach (var claim in Claims(languages, language, input, []))
        {
            if (claim.Result is not PageRoute { IsDraft: false } || !kept.TryGetValue(claim.File, out var parsed))
            {
                continue;
            }

            var name = claim.Neutral.StartsWith(prefix, StringComparison.Ordinal) ? claim.Neutral[prefix.Length..] : "";
            var stem =
                name.EndsWith(".md", StringComparison.Ordinal)
                && !name.Contains('/', StringComparison.Ordinal)
                && name is not "index.md"
                    ? name[..^3]
                    : null;
            sources.Add(new AuthorSource(new ContentPath(claim.File), stem, parsed.Item1.Values));
        }

        return sources;
    }

    // The author addresses are served unless real content lies there (it wins); the author is then dropped from the map.
    private void AddAuthorRoutes(
        Dictionary<string, RouteResolution> served,
        Dictionary<string, List<string>> claimed,
        AuthorMap authors,
        List<ContentDiagnostic> found
    )
    {
        foreach (var warning in authors.Warnings)
        {
            LogTermWarning(_logger, warning.Code, Clean(warning.Message), Clean(warning.File));
            found.Add(new(warning.Code, warning.Message, warning.File) { Arguments = warning.Arguments });
        }

        var dropped = new List<string>();
        foreach (var author in authors.Authors())
        {
            var address = AuthorAddresses.Author(author.Id);
            if (
                IsTaken(
                    served,
                    claimed,
                    address,
                    found,
                    ContentDiagnosticCodes.AuthorAddressCollision,
                    "an author address"
                )
            )
            {
                dropped.Add(author.Id);
            }
            else
            {
                Serve(served, address, new AuthorRoute(author.Id, author.Name));
            }
        }

        authors.Remove(dropped);
        if (
            authors.Authors().Count > 0
            && !IsTaken(
                served,
                claimed,
                AuthorAddresses.Overview,
                found,
                ContentDiagnosticCodes.AuthorAddressCollision,
                "an author address"
            )
        )
        {
            Serve(served, AuthorAddresses.Overview, new AuthorOverviewRoute());
        }
    }

    private static void Serve(Dictionary<string, RouteResolution> served, string address, RouteResolution route)
    {
        served[address] = route;
        served[address.TrimEnd('/')] = new RouteRedirect(address, false);
    }

    private bool IsTaken(
        Dictionary<string, RouteResolution> served,
        Dictionary<string, List<string>> claimed,
        string address,
        List<ContentDiagnostic> found,
        string code = ContentDiagnosticCodes.TermAddressCollision,
        string what = "a term address"
    )
    {
        var plain = address.TrimEnd('/');
        if (!served.ContainsKey(address) && !served.ContainsKey(plain))
        {
            return false;
        }

        var files = claimed.GetValueOrDefault(plain) ?? [];
        var message = $"The address '{address}' is taken by content and is not served as {what}.";
        LogTermWarning(_logger, code, Clean(message), Clean(string.Join(", ", files)));
        Report(
            found,
            code,
            message,
            files.Count == 0 ? [address] : files.Distinct(),
            ContentDiagnosticArguments.Of(("address", address))
        );
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code}: {Message} ({File}).")]
    private static partial void LogTermWarning(ILogger logger, string code, string message, string file);

    // Aliases come after real content and the derived addresses of moved pages, so every existing address wins; an
    // address claimed by several pages is not served. The decision does not depend on order.
    private List<AliasRoute> ApplyAliases(
        List<Claim> claims,
        Dictionary<string, RouteResolution> routes,
        Dictionary<string, ContentAddress> addresses,
        Dictionary<string, List<string>> claimed,
        List<ContentDiagnostic> found
    )
    {
        var wanted = new List<(string Alias, string File, string Target, bool IsDraft, string Neutral)>();
        var total = 0;
        foreach (var claim in claims.Where(c => c.Result is PageRoute).OrderBy(c => c.File, StringComparer.Ordinal))
        {
            if (claim.Entry.Aliases is not { Count: > 0 } aliases || !addresses.TryGetValue(claim.File, out var served))
            {
                continue;
            }

            var cut = Math.Max(0, Math.Min(aliases.Count, AliasRules.MaxTotal - total));
            total += cut;
            wanted.AddRange(
                aliases.Take(cut).Select(a => (a, claim.File, served.Address, served.IsDraft, claim.Neutral))
            );
            if (cut < aliases.Count)
            {
                var message =
                    $"{aliases.Count - cut} alias(es) of '{claim.File}' are ignored: only {AliasRules.MaxTotal} aliases are used in total.";
                LogAliasIgnored(_logger, Clean(claim.File));
                found.Add(
                    new(ContentDiagnosticCodes.InvalidAlias, message, claim.File)
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "total"),
                            ("file", claim.File),
                            ("count", (aliases.Count - cut).ToString(CultureInfo.InvariantCulture)),
                            ("limit", AliasRules.MaxTotal.ToString(CultureInfo.InvariantCulture))
                        ),
                    }
                );
            }
        }

        var result = new List<AliasRoute>();
        foreach (
            var group in wanted
                .GroupBy(w => w.Alias, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
        )
        {
            var files = group
                .Select(w => w.File)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();
            if (routes.ContainsKey(group.Key) || claimed.ContainsKey(group.Key))
            {
                foreach (var file in files)
                {
                    LogAliasCollision(_logger, Clean(group.Key), Clean(file));
                    found.Add(
                        new(
                            ContentDiagnosticCodes.AliasCollision,
                            $"Alias '{group.Key}' of '{file}' is dropped: it equals an existing address, which keeps working.",
                            file
                        )
                        {
                            Arguments = ContentDiagnosticArguments.Of(
                                ("kind", "existing"),
                                ("alias", group.Key),
                                ("file", file)
                            ),
                        }
                    );
                }
            }
            else if (files.Count > 1)
            {
                var list = string.Join(", ", files);
                LogAliasCollision(_logger, Clean(group.Key), Clean(list));
                Report(
                    found,
                    ContentDiagnosticCodes.AliasCollision,
                    $"Alias '{group.Key}' is claimed by several pages and is not served: {list}.",
                    files,
                    ContentDiagnosticArguments.Of(("kind", "several"), ("alias", group.Key), ("files", list))
                );
            }
            else
            {
                var (alias, file, target, draft, plain) = group.First();
                routes[alias] = new RouteRedirect(target, draft);
                result.Add(new(alias, CanonicalForms.OfPage(plain, target), draft));
            }
        }

        return result;
    }

    private static bool Served(Dictionary<string, RouteResolution> routes, Claim c) =>
        routes.TryGetValue(c.Route, out var served) && ReferenceEquals(served, c.Result);

    // Collisions are decided on the table before any permalink is applied, so the outcome does not depend on order.
    // The page-local files of a moved page claim <permalink>/<file>; they take part like the permalink itself.
    private List<(Claim Page, Claim File, string Target)> ApplyPermalinks(
        List<Claim> claims,
        ILookup<string, Claim> filesByFolder,
        Dictionary<string, RouteResolution> routes,
        Dictionary<string, ContentAddress> addresses,
        List<ContentDiagnostic> found
    )
    {
        var movable = claims.Where(c => c.Entry.Permalink is { } p && p != c.Route && Served(routes, c)).ToList();
        var fileMoves = new List<(Claim Page, Claim File, string Target)>();
        var unmovable = new List<(Claim Page, Claim File, string Reason)>();
        foreach (var page in movable.Where(c => c.Neutral.EndsWith("/index.md", StringComparison.Ordinal)))
        {
            var permalink = page.Entry.Permalink!;
            foreach (var file in filesByFolder[DirOf(page.Neutral)])
            {
                var target = PermalinkRules.MovedAddress(permalink, file.Entry.Title);
                if (PermalinkRules.CheckKey(target, _reserved) is { } reason)
                {
                    unmovable.Add((page, file, reason));
                }
                else
                {
                    fileMoves.Add((page, file, target));
                }
            }
        }

        var voided = new HashSet<string>(StringComparer.Ordinal);
        var targets = movable
            .Select(c => (Target: c.Entry.Permalink!, Claim: c, IsFile: false))
            .Concat(fileMoves.Select(m => (m.Target, Claim: m.File, IsFile: true)));
        foreach (var group in targets.GroupBy(t => t.Target, StringComparer.Ordinal))
        {
            var others = claims.Where(c => string.Equals(c.Route, group.Key, StringComparison.Ordinal)).ToList();
            if (group.Count() == 1 && others.Count == 0)
            {
                continue;
            }

            var files = group
                .Select(t => t.Claim.File)
                .Concat(others.Select(c => c.File))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            var list = string.Join(", ", files);
            if (group.Any(t => t.IsFile))
            {
                LogAddressCollision(_logger, Clean(group.Key), Clean(list));
            }
            else
            {
                LogPermalinkCollision(_logger, Clean(group.Key), Clean(list));
            }

            Report(
                found,
                ContentDiagnosticCodes.PermalinkCollision,
                $"Address '{group.Key}' is claimed by several files or equals another address and is not served: {list}.",
                files,
                ContentDiagnosticArguments.Of(("kind", "stored"), ("address", group.Key), ("files", list))
            );

            _ = routes.Remove(group.Key);
            voided.UnionWith(group.Select(t => t.Claim.File));
            foreach (var other in others)
            {
                _ = addresses.Remove(other.File);
            }
        }

        foreach (var claim in movable.Where(c => !voided.Contains(c.File)))
        {
            var permalink = claim.Entry.Permalink!;
            var page = (PageRoute)claim.Result;
            routes[permalink] = page;
            addresses[claim.File] = new(permalink, page.IsDraft);
            if (routes.ContainsKey(claim.Route))
            {
                routes[claim.Route] = new RouteRedirect(permalink, page.IsDraft);
            }
        }

        // A file that cannot follow its moved page is not served at its old address either.
        foreach (var (page, file, reason) in unmovable.Where(m => !voided.Contains(m.Page.File)))
        {
            var reasonText = PermalinkRules.ReasonText(reason);
            LogAssetNotMoved(_logger, Clean(file.File), Clean(page.Entry.Permalink), Clean(reasonText));
            found.Add(
                new(
                    ContentDiagnosticCodes.AssetNotMoved,
                    $"'{file.File}' does not follow the permalink '{page.Entry.Permalink}' of its page and is not served: {reasonText}.",
                    file.File
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "stored"),
                        ("file", file.File),
                        ("permalink", page.Entry.Permalink!),
                        ("reason", reason)
                    ),
                }
            );
            _ = routes.Remove(file.Route);
        }

        foreach (var (_, file, target) in fileMoves.Where(m => !voided.Contains(m.Page.File)))
        {
            if (voided.Contains(file.File))
            {
                _ = routes.Remove(file.Route);
                continue;
            }

            var asset = (PageAssetRoute)file.Result;
            routes[target] = asset;
            if (routes.ContainsKey(file.Route))
            {
                routes[file.Route] = new RouteRedirect(target, asset.IsDraft);
            }
        }

        return fileMoves;
    }
}
