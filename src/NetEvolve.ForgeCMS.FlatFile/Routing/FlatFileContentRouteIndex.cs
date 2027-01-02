namespace NetEvolve.ForgeCMS.FlatFile.Routing;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Localization;

/// <summary>
/// <see cref="IContentRouteIndex"/> over the content root. It reads and parses the files of every collection; the
/// routing rules, shared with the other stores, build the route table from them. Resolving a path is an ordinal
/// dictionary lookup, so a request path never reaches the file system. Problems in single files are reported by
/// <see cref="FlatFileContentStore"/>, which scans the same files; this index only reports the collisions between
/// collections.
/// </summary>
public sealed partial class FlatFileContentRouteIndex : IContentRouteIndex
{
    private readonly PathGuard _guard;
    private readonly int _parallelism;
    private readonly ILogger<FlatFileContentRouteIndex> _logger;
    private readonly FlatFileContentStore? _store;
    private readonly IContentDiagnosticsSink? _sink;
    private readonly ContentTypeRegistry? _contentTypes;
    private readonly FlatFileMeters? _meters;
    private readonly FlatFileActivities? _activities;
    private readonly ContentRouteTable _routes;

    // The parsed files of the last build, and those of the running one (builds do not overlap).
    private IReadOnlyDictionary<string, (FrontMatterDocument Document, string Version)> _parsed =
        new Dictionary<string, (FrontMatterDocument, string)>();
    private Dictionary<string, (FrontMatterDocument, string)> _kept = [];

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
        _parallelism = options.Value.MaxDegreeOfParallelism;
        _logger = logger;
        _store = store;
        _sink = sink;
        _meters = meters;
        _activities = activities;
        _contentTypes = contentTypes;
        _routes = new ContentRouteTable(configuration, logger, reserved, Read, Run);
        _ = _routes.Rebuild();
    }

    /// <inheritdoc/>
    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct) =>
        _routes.ResolveAsync(requestPath, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct) => _routes.GetAliasesAsync(ct);

    /// <inheritdoc/>
    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct) =>
        _routes.GetAddressAsync(path, ct);

    /// <inheritdoc/>
    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct) =>
        _routes.GetOverviewAddressAsync(collection, ct);

    /// <inheritdoc/>
    public ValueTask<string?> GetLocalizedOverviewAddressAsync(
        string collection,
        string language,
        CancellationToken ct
    ) => _routes.GetLocalizedOverviewAddressAsync(collection, language, ct);

    /// <inheritdoc/>
    public ValueTask<ListedItems> GetLocalizedListedItemsAsync(
        string collection,
        string language,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    ) => _routes.GetLocalizedListedItemsAsync(collection, language, folder, sort, page, pageSize, ct);

    /// <inheritdoc/>
    public ValueTask<TermListing?> GetLocalizedTermItemsAsync(
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    ) => _routes.GetLocalizedTermItemsAsync(kind, language, slug, page, pageSize, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetLocalizedTermsAsync(
        TermKind kind,
        string language,
        CancellationToken ct
    ) => _routes.GetLocalizedTermsAsync(kind, language, ct);

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: one dictionary lookup for the page and one per language; no file is read.
    /// </remarks>
    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct) =>
        _routes.GetLanguageVersionsAsync(address, ct);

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
    ) => _routes.GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);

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
    ) => _routes.GetTermItemsAsync(kind, slug, page, pageSize, ct);

    /// <inheritdoc/>
    /// <remarks>Cost: the author map is built with the route table; a call reads no file.</remarks>
    public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct) =>
        _routes.GetAuthorItemsAsync(id, page, pageSize, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct) => _routes.GetAuthorsAsync(ct);

    /// <inheritdoc/>
    public ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
        string language,
        string id,
        int page,
        int pageSize,
        CancellationToken ct
    ) => _routes.GetLocalizedAuthorItemsAsync(language, id, page, pageSize, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct) =>
        _routes.GetLocalizedAuthorsAsync(language, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct) =>
        _routes.GetTermsAsync(kind, ct);

    /// <inheritdoc/>
    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    ) => _routes.ValidatePermalinkAsync(path, permalink, ct);

    /// <inheritdoc/>
    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct) =>
        _routes.GetProspectiveAddressAsync(path, permalink, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    ) => _routes.GetProspectiveCollisionsAsync(path, permalink, ct);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    ) => _routes.GetProspectiveUnmovedFilesAsync(path, permalink, ct);

    /// <inheritdoc/>
    /// <remarks>
    /// Cost: a rebuild of the route table (the files are re-read only when their version changed). Changes are
    /// measured against the state the previous call returned, not against the table before this call, so a rebuild of
    /// the file watcher in between does not swallow a change. A failed rebuild throws, so the caller can retry.
    /// </remarks>
    public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken) =>
        _routes.ReEvaluateAsync(at, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>Cost: a rebuild of the route table. A failed rebuild throws and keeps the old table.</remarks>
    public ValueTask RefreshAsync(CancellationToken cancellationToken) => _routes.RefreshAsync(cancellationToken);

    /// <summary>
    /// Scans the content root again and swaps the route table. A failed rebuild keeps the old table and logs the
    /// failure. Used by the file watcher (WP-112).
    /// </summary>
    /// <param name="at">
    /// The current instant that <c>publishAt</c> is evaluated against, or <see langword="null"/> to keep the instant
    /// of the last evaluation. The index reads no clock.
    /// </param>
    /// <returns><see langword="true"/> when the new table was applied.</returns>
    internal bool Rebuild(DateTimeOffset? at = null) => _routes.Rebuild(at);

    private bool Run(Func<IReadOnlyList<ContentDiagnosticEntry>> build)
    {
        var started = _meters?.Begin() ?? 0;
        var activity = _activities?.BeginBuild();
        try
        {
            _kept = new Dictionary<string, (FrontMatterDocument, string)>(StringComparer.Ordinal);
            var found = build();
            _parsed = _kept;
            ContentDiagnosticReporter.ReportEntries(_sink, _logger, ContentDiagnosticReporter.RouteOwner, found);
            // The route table is current again: failed refreshes reported by the core are obsolete.
            ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.RefreshOwner, []);
            ContentDiagnosticReporter.Rebuilt(_sink, _logger);
            _meters?.End(started, true);
            _activities?.EndBuild(activity, true);
            return true;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or AggregateException)
        {
            LogRebuildFailed(_logger, ex);
            _meters?.End(started, false);
            _activities?.EndBuild(activity, false);
            return false;
        }
    }

    // The files of one collection, read and parsed; every language shares them.
    private CollectionContent Read(
        SiteConfiguration configuration,
        CollectionDefinition collection,
        List<ContentDiagnosticEntry>? report
    )
    {
        var languages = new FileLanguages(configuration);
        var empty = new CollectionContent(collection, [], [], new Dictionary<string, RouteDocument>());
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
                _store?.ParsedFiles() ?? _parsed,
                _contentTypes,
                collection.Name
            )
        );

        var documents = new Dictionary<string, RouteDocument>(StringComparer.Ordinal);
        foreach (var (path, (document, version)) in parsed)
        {
            var retained = ContentIndex.Retain(path, document);
            _kept[path] = (retained, version);
            documents[path] = new(
                document.Id ?? ContentIndex.DeriveId(path),
                document.Title,
                document.Date,
                document.Order,
                retained.Values,
                retained.Body
            );
        }

        report?.AddRange(
            ignored.OrderBy(d => d.Path, StringComparer.Ordinal).Select(ContentDiagnosticReporter.ToEntry)
        );
        return new(collection, pages, assets, documents);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Rebuilding the route index failed, keeping the old index.")]
    private static partial void LogRebuildFailed(ILogger logger, Exception exception);
}
