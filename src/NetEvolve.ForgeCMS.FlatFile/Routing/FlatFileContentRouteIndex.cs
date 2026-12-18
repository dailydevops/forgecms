namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.FlatFile.Content;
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
    private IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)> _parsed =
        new Dictionary<string, (FrontMatterDocument, string)>();
    private volatile RouteTable _table = new([], [], [], [], [], [], [], TermMap.Empty, [], null);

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
        ReservedPrefixSet? reserved = null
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

        return ValueTask.FromResult(_table.Overviews.GetValueOrDefault(collection));
    }

    // Languages come with the loader (#264): until then every site is a single-language site and the one language
    // is the default language of the configuration.
    private bool IsOnlyLanguage(string language) =>
        string.Equals(language, _configuration.Current.Language, StringComparison.Ordinal);

    /// <inheritdoc/>
    public ValueTask<string?> GetLocalizedOverviewAddressAsync(string collection, string language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);

        return IsOnlyLanguage(language) ? GetOverviewAddressAsync(collection, ct) : ValueTask.FromResult<string?>(null);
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
        if (IsOnlyLanguage(language))
        {
            return GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);
        }

        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);
        return ValueTask.FromResult(new ListedItems([], 0));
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
        if (IsOnlyLanguage(language))
        {
            return GetTermItemsAsync(kind, slug, page, pageSize, ct);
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

        return IsOnlyLanguage(language)
            ? GetTermsAsync(kind, ct)
            : ValueTask.FromResult<IReadOnlyList<TermSummary>>([]);
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(address);

        IReadOnlyList<LanguageVersion> versions = _table.Routes.GetValueOrDefault(address) is PageRoute page
            ? [new(_configuration.Current.Language, address, page.IsDraft)]
            : [];
        return ValueTask.FromResult(versions);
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
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, CollectionDefinition.MaxPageSize);

        if (!_table.Listed.TryGetValue(collection, out var items))
        {
            return ValueTask.FromResult(new ListedItems([], 0));
        }

        var definition = folder is null
            ? null
            : _configuration.Current.Collections.FirstOrDefault(c => c.Name == collection);
        var matches = items
            .Where(i =>
                folder is not { } f
                || (definition is not null && FlatFileContentStore.InFolder(i.Path.Value, f.Value, definition))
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
        return ValueTask.FromResult(new ListedItems(paths, matches.Count));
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

        return ValueTask.FromResult(_table.Terms.Listing(kind, slug, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_table.Terms.Terms(kind));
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
            IsTaken(path, PermalinkRules.Normalize(permalink))
                ? new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.PermalinkCollision,
                    "Another item already has this address."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "draft"),
                        ("address", PermalinkRules.Normalize(permalink))
                    ),
                }
                : PermalinkValidation.Valid
        );
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var page = Prospect(path, permalink);
        return ValueTask.FromResult(
            page is null ? null : CanonicalForms.OfPage(path.Value, page.Permalink ?? page.Route)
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
        if (Prospect(path, permalink) is { } page)
        {
            var derivedTaken = page.Permalink != page.Route && IsTaken(path, page.Route);
            if (derivedTaken)
            {
                collisions.Add(
                    new(
                        page.Route,
                        ContentDiagnosticCodes.DuplicateRoute,
                        "Another item already has the address of this page; it would not be served."
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("address", page.Route)),
                    }
                );
            }

            // A page whose permalink or derived address is contested moves nothing, so its files claim nothing new.
            if (MovedFileNames(path, page) is var (moved, names))
            {
                foreach (var name in names)
                {
                    var address = PermalinkRules.MovedAddress(moved, name);
                    if (PermalinkRules.Check(address, _reserved) is null && IsTaken(path, address))
                    {
                        collisions.Add(
                            new(
                                address,
                                ContentDiagnosticCodes.PermalinkCollision,
                                $"The page-local file '{name}' would get the address '{address}', which another item already has; it would not be served."
                            )
                            {
                                Arguments = ContentDiagnosticArguments.Of(
                                    ("kind", "draftFile"),
                                    ("file", name),
                                    ("address", address)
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
        if (Prospect(path, permalink) is { } page && MovedFileNames(path, page) is var (moved, names))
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
    // moves nothing). At most MaxProspectiveFiles names are returned.
    private (string Permalink, IEnumerable<string> Names)? MovedFileNames(ContentPath path, LookupEntry page) =>
        page.Permalink is { } moved
        && moved != page.Route
        && !IsTaken(path, page.Route)
        && !IsTaken(path, moved)
        && _table.Files.TryGetValue(DirOf(path.Value), out var names)
        && path.Value.EndsWith("/index.md", StringComparison.Ordinal)
            ? (moved, names.Take(MaxProspectiveFiles))
            : null;

    // Whether an item other than the given one claims the address (before or through a permalink), served or not.
    private bool IsTaken(ContentPath path, string address) =>
        _table.Claimed.TryGetValue(address, out var files) && files.Any(f => f != path.Value);

    // The rules are those of indexing: the lookup builder derives the route and judges the permalink for a collection
    // that holds just this one file. Nothing is read, stored or indexed.
    private LookupEntry? Prospect(ContentPath path, string? permalink)
    {
        if (!path.Value.EndsWith(".md", StringComparison.Ordinal))
        {
            return null;
        }

        foreach (var collection in _configuration.Current.Collections)
        {
            var prefix = collection.Folder + "/";
            if (!path.Value.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var front = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (permalink is not null)
            {
                front["permalink"] = permalink;
            }

            return ContentIndexBuilder
                .Build(collection, [new LookupFile(path.Value[prefix.Length..], front)], _reserved)
                .Entries.FirstOrDefault(e => e.Kind == LookupEntryKind.Page);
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

            try
            {
                var kept = new Dictionary<string, (FrontMatterDocument, string)>(StringComparer.Ordinal);
                var found = new List<ContentDiagnostic>();
                _table = Build(kept, found);
                _parsed = kept;
                ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.RouteOwner, found);
                ContentDiagnosticReporter.Rebuilt(_sink, _logger);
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
        var claims = new List<Claim>();
        foreach (var collection in configuration.Collections)
        {
            claims.AddRange(Claims(configuration, collection, kept));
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
            .ToLookup(c => DirOf(c.File), StringComparer.Ordinal);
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
                    claim.Entry.Title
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
            if (claim.Result is PageRoute { } scheduledPage && claim.Entry.PublishAt is { } due)
            {
                scheduled[claim.File] = (scheduledPage.Id, scheduledPage.IsDraft);
                if (_now is { } now && due > now && (nextDue is not { } earliest || due < earliest))
                {
                    nextDue = due;
                }
            }
        }

        var served = CanonicalForms.Routes(routes);
        var terms = TermMap.Build(termSources);
        AddTermRoutes(served, claimed, terms, found);

        return new(
            served,
            addresses.ToDictionary(
                a => a.Key,
                a => new ContentAddress(CanonicalForms.OfPage(a.Key, a.Value.Address), a.Value.IsDraft),
                StringComparer.Ordinal
            ),
            configuration.Collections.ToDictionary(
                c => c.Name,
                c => CanonicalForms.Slash(ContentIndexBuilder.RootRoute(c)),
                StringComparer.Ordinal
            ),
            claimed,
            filesByFolder.ToDictionary(
                g => g.Key,
                g => g.Select(c => c.Entry.Title).Order(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal
            ),
            listed,
            aliasList,
            terms,
            scheduled,
            nextDue
        );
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

    private static void Serve(Dictionary<string, RouteResolution> served, string address, RouteResolution route)
    {
        served[address] = route;
        served[address.TrimEnd('/')] = new RouteRedirect(address, false);
    }

    private bool IsTaken(
        Dictionary<string, RouteResolution> served,
        Dictionary<string, List<string>> claimed,
        string address,
        List<ContentDiagnostic> found
    )
    {
        var plain = address.TrimEnd('/');
        if (!served.ContainsKey(address) && !served.ContainsKey(plain))
        {
            return false;
        }

        var files = claimed.GetValueOrDefault(plain) ?? [];
        var message = $"The address '{address}' is taken by content and is not served as a term address.";
        LogTermWarning(
            _logger,
            ContentDiagnosticCodes.TermAddressCollision,
            Clean(message),
            Clean(string.Join(", ", files))
        );
        Report(
            found,
            ContentDiagnosticCodes.TermAddressCollision,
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
        var wanted = new List<(string Alias, string File, string Target, bool IsDraft)>();
        var total = 0;
        foreach (var claim in claims.Where(c => c.Result is PageRoute).OrderBy(c => c.File, StringComparer.Ordinal))
        {
            if (claim.Entry.Aliases is not { Count: > 0 } aliases || !addresses.TryGetValue(claim.File, out var served))
            {
                continue;
            }

            var cut = Math.Max(0, Math.Min(aliases.Count, AliasRules.MaxTotal - total));
            total += cut;
            wanted.AddRange(aliases.Take(cut).Select(a => (a, claim.File, served.Address, served.IsDraft)));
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
                var (alias, file, target, draft) = group.First();
                routes[alias] = new RouteRedirect(target, draft);
                result.Add(new(alias, CanonicalForms.OfPage(file, target), draft));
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
        foreach (var page in movable.Where(c => c.File.EndsWith("/index.md", StringComparison.Ordinal)))
        {
            var permalink = page.Entry.Permalink!;
            foreach (var file in filesByFolder[DirOf(page.File)])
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

    private sealed record Claim(string Route, RouteResolution Result, string File, LookupEntry Entry);

    private sealed record RouteTable(
        Dictionary<string, RouteResolution> Routes,
        Dictionary<string, ContentAddress> Addresses,
        Dictionary<string, string> Overviews,
        Dictionary<string, List<string>> Claimed,
        Dictionary<string, string[]> Files,
        Dictionary<string, List<ContentItem>> Listed,
        IReadOnlyList<AliasRoute> Aliases,
        TermMap Terms,
        Dictionary<string, (ContentId Id, bool IsDraft)> Scheduled,
        DateTimeOffset? NextDue
    );

    private List<Claim> Claims(
        SiteConfiguration configuration,
        CollectionDefinition collection,
        Dictionary<string, (FrontMatterDocument, string)> kept
    )
    {
        string folder;
        try
        {
            folder = _guard.Resolve(collection.Folder);
        }
        catch (InvalidContentPathException)
        {
            return [];
        }

        if (!Directory.Exists(folder))
        {
            return [];
        }

        var ignored = new ConcurrentBag<ContentDiagnostic>();
        var files = new List<string>();
        var assets = new List<string>();
        ContentIndex.Walk(
            new DirectoryInfo(folder),
            collection.Folder,
            configuration,
            collection,
            files,
            assets,
            ignored
        );
        var parsed = new ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)>(
            StringComparer.Ordinal
        );
        _ = Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = _parallelism }, path =>
            ContentIndex.Read(_guard, path, parsed, ignored, _store?.Index.Parsed ?? _parsed)
        );

        foreach (var (path, (document, version)) in parsed)
        {
            kept[path] = (ContentIndex.Retain(path, document), version);
        }

        var prefix = collection.Folder + "/";
        var lookup = parsed
            .Select(p => new LookupFile(
                p.Key[prefix.Length..],
                p.Value.Document.Values,
                p.Key.EndsWith("/_index.md", StringComparison.Ordinal) ? p.Value.Document.Body : string.Empty
            ))
            .Concat(assets.Select(a => new LookupFile(a[prefix.Length..])));
        var entries = ContentIndexBuilder.Build(collection, lookup, _reserved, _now).Entries;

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
                ToResolution(collection, e, parsed, draftFolders),
                e.Path.Value,
                e
            )),
        ];
    }

    private static RouteResolution ToResolution(
        CollectionDefinition collection,
        LookupEntry entry,
        ConcurrentDictionary<string, (FrontMatterDocument Document, string Version)> parsed,
        HashSet<string> draftFolders
    )
    {
        var path = entry.Path.Value;
        var section = entry.Section is null
            ? null
            : new RouteSection(entry.Section.Path, entry.Section.FrontMatter, entry.Section.Body);
        switch (entry.Kind)
        {
            case LookupEntryKind.Page:
                return new PageRoute(
                    entry.Path,
                    new ContentId(parsed[path].Document.Id ?? ContentIndex.DeriveId(path)),
                    collection.Name,
                    entry.Metadata,
                    entry.IsDraft,
                    section
                );
            case LookupEntryKind.PageAsset:
                return new PageAssetRoute(new AssetPath(path), draftFolders.Contains(DirOf(path)));
            default:
                // The overview of a section file is named by that file; an automatic overview by its folder.
                var folder = path.EndsWith("/_index.md", StringComparison.Ordinal) ? DirOf(path) : path;
                return new SectionOverviewRoute(collection.Name, new ContentPath(folder), entry.Title, section);
        }
    }
}
