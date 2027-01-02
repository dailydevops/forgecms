namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using System.Collections;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// In-memory <see cref="IContentRouteIndex"/> for tests, built from seed collections and files. It implements the
/// lookup rules of the concept independently of the flat-file store: every file claims a route; a route claimed
/// by more than one file is not served.
/// </summary>
public sealed partial class InMemoryContentRouteIndex : IContentRouteIndex
{
    private readonly Dictionary<string, RouteResolution> _routes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ContentAddress> _addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _overviews = new(StringComparer.Ordinal);
    private readonly List<Claim> _claims = [];
    private readonly List<(string Owner, string Address)> _movedFiles = [];
    private readonly Dictionary<string, List<string>> _assetNames = new(StringComparer.Ordinal);
    private readonly List<RouteSeedSource> _collections;
    private readonly List<ContentItem> _listed = [];
    private readonly ReservedPrefixSet _reserved;
    private TermMap _terms = TermMap.Empty;
    private AuthorMap _authors = AuthorMap.Empty;
    private readonly List<RouteSeedFile> _fallbackProfiles;
    private readonly bool _otherLanguage;
    private readonly List<RouteSeedFile> _files;
    private DateTimeOffset? _at;
    private Dictionary<string, (ContentId Id, bool IsDraft)> _scheduled = new(StringComparer.Ordinal);
    private Dictionary<string, (ContentId Id, bool IsDraft)> _announced = new(StringComparer.Ordinal);
    private DateTimeOffset? _nextDue;
    private readonly string _language;
    private readonly List<AliasRoute> _aliases = [];
    private readonly List<(string Alias, string File)> _aliasFiles = [];

    /// <summary>Initializes a new instance of the <see cref="InMemoryContentRouteIndex"/> class.</summary>
    /// <param name="collections">The collections, in configuration order.</param>
    /// <param name="files">The files below the content root.</param>
    /// <param name="reserved">The reserved prefixes; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="language">The tag of the default language.</param>
    /// <param name="fallbackProfiles">
    /// The profile files of the default language, used for the authors this language has no profile for.
    /// </param>
    /// <param name="languages">
    /// The content languages in configuration order, or <see langword="null"/>. With fewer than two entries the site is
    /// single-language and nothing about languages is looked at; otherwise the language rules of
    /// <see cref="IContentRouteIndex"/> apply and <paramref name="language"/> must be an entry.
    /// </param>
    public InMemoryContentRouteIndex(
        IEnumerable<RouteSeedSource> collections,
        IEnumerable<RouteSeedFile> files,
        ReservedPrefixSet? reserved = null,
        string language = "en",
        IReadOnlyList<SiteLanguage>? languages = null,
        IEnumerable<RouteSeedFile>? fallbackProfiles = null
    )
    {
        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);

        _reserved = reserved ?? ReservedPrefixSet.Default;
        _language = language;

        var all = files.ToList();
        _files = all;
        _collections = collections.ToList();
        _fallbackProfiles = fallbackProfiles?.ToList() ?? [];
        _otherLanguage = fallbackProfiles is not null;
        if (!_collections.Any(c => c.Folder == AuthorMap.Folder))
        {
            _collections.Add(new RouteSeedSource("authors", AuthorMap.Folder, "/{slug}"));
        }

        if (languages is { Count: > 1 })
        {
            _multi = new LanguageSet(_collections, all, _reserved, languages, language);
            return;
        }

        Build(null);
        _announced = _scheduled;
    }

    // Everything the instant decides is rebuilt from the seed files; the index itself reads no clock.
    private void Build(DateTimeOffset? at)
    {
        _at = at;
        _routes.Clear();
        _addresses.Clear();
        _overviews.Clear();
        _claims.Clear();
        _movedFiles.Clear();
        _assetNames.Clear();
        _listed.Clear();
        _aliases.Clear();
        _aliasFiles.Clear();
        _scheduled = new(StringComparer.Ordinal);
        _nextDue = null;
        var all = _files;
        var claims = new List<Claim>();
        var profile = _collections.First(c => c.Folder == AuthorMap.Folder);
        foreach (var collection in _collections.Where(c => c != profile))
        {
            claims.AddRange(Claims(collection, all));
            _overviews[collection.Name] = Fill(collection.Pattern, string.Empty);
        }

        _claims.AddRange(claims);
        foreach (var group in claims.GroupBy(c => c.Route, StringComparer.Ordinal).Where(g => g.Count() == 1))
        {
            var claim = group.Single();
            _routes[group.Key] = claim.Result;
            if (claim.Result is PageRoute page)
            {
                _addresses[claim.File] = new ContentAddress(group.Key, page.IsDraft);
            }
        }

        ApplyPermalinks(claims);
        ApplyAliases(claims);
        MakeFoldersEndWithASlash();
        // The listing names the canonical form of the target, which exists only now.
        _aliases.AddRange(
            _aliasFiles.Select(a => new AliasRoute(a.Alias, _addresses[a.File].Address, _addresses[a.File].IsDraft))
        );

        // The publicly listed items: pages with a public address that are not drafts. Sort fields come from the
        // page's own front matter, as the store reads them.
        var seeds = all.ToDictionary(f => f.Path, StringComparer.Ordinal);
        var termSources = new List<TermSource>();
        foreach (var claim in claims)
        {
            if (
                claim.Result is PageRoute page
                && _addresses.TryGetValue(claim.File, out var address)
                && !address.IsDraft
            )
            {
                var front = seeds[claim.File].FrontMatter;
                var item = new ContentItem
                {
                    Id = page.Id,
                    Collection = page.Collection,
                    Path = page.Path,
                    Title =
                        front.TryGetValue("title", out var title) && title is string text
                            ? text
                            : System.IO.Path.GetFileNameWithoutExtension(claim.File),
                    Date = front.TryGetValue("date", out var date) ? ToDate(date) : null,
                    Order = front.TryGetValue("order", out var order) ? ToOrder(order) : null,
                };
                _listed.Add(item);
                termSources.Add(new TermSource(item.Path, item.Title, item.Date, front));
            }
        }

        _terms = TermMap.Build(termSources);
        AddTermRoutes();
        _authors = AuthorMap.Build(
            ProfileSources(profile, all, seeds),
            ProfileSources(
                profile,
                _fallbackProfiles,
                _fallbackProfiles.ToDictionary(f => f.Path, StringComparer.Ordinal)
            ),
            termSources
        );
        if (_otherLanguage)
        {
            // A language serves an author only with a visible post or an own valid profile.
            var own = AuthorMap
                .Build(ProfileSources(profile, all, seeds), [], [])
                .Authors()
                .Select(x => x.Id)
                .ToHashSet(StringComparer.Ordinal);
            _authors.Remove([.. _authors.Authors().Where(x => x.Count == 0 && !own.Contains(x.Id)).Select(x => x.Id)]);
        }

        AddAuthorRoutes();
    }

    // The published profile files directly in the folder; the file name without the extension is the stem.
    private List<AuthorSource> ProfileSources(
        RouteSeedSource profile,
        List<RouteSeedFile> files,
        Dictionary<string, RouteSeedFile> seeds
    )
    {
        var prefix = profile.Folder + "/";
        var sources = new List<AuthorSource>();
        foreach (var claim in Claims(profile, files))
        {
            if (claim.Result is not PageRoute { IsDraft: false })
            {
                continue;
            }

            var rel = claim.File.StartsWith(prefix, StringComparison.Ordinal) ? claim.File[prefix.Length..] : "";
            var stem =
                !rel.Contains('/', StringComparison.Ordinal)
                && rel.EndsWith(".md", StringComparison.Ordinal)
                && rel != "index.md"
                    ? rel[..^3]
                    : null;
            sources.Add(new AuthorSource(new ContentPath(claim.File), stem, seeds[claim.File].FrontMatter));
        }

        return sources;
    }

    // Real content at an author address wins: the author is dropped from the map and not served.
    private void AddAuthorRoutes()
    {
        bool Taken(string address) => _routes.ContainsKey(address) || _routes.ContainsKey(address.TrimEnd('/'));

        void Serve(string address, RouteResolution route)
        {
            _routes[address] = route;
            _routes[address.TrimEnd('/')] = new RouteRedirect(address, false);
        }

        _authors.Remove(_authors.Authors().Where(a => Taken(AuthorAddresses.Author(a.Id))).Select(a => a.Id).ToList());
        foreach (var author in _authors.Authors())
        {
            Serve(AuthorAddresses.Author(author.Id), new AuthorRoute(author.Id, author.Name));
        }

        if (_authors.Authors().Count > 0 && !Taken(AuthorAddresses.Overview))
        {
            Serve(AuthorAddresses.Overview, new AuthorOverviewRoute());
        }
    }

    /// <inheritdoc/>
    public ValueTask<AuthorListing?> GetAuthorItemsAsync(string id, int page, int pageSize, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(id);
        if (_multi is not null)
        {
            return GetLocalizedAuthorItemsAsync(_multi.Default.Tag, id, page, pageSize, ct);
        }

        return ValueTask.FromResult(_authors.Listing(id, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetAuthorsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetLocalizedAuthorsAsync(_multi.Default.Tag, ct);
        }

        return ValueTask.FromResult(_authors.Authors());
    }

    /// <inheritdoc/>
    public async ValueTask<AuthorListing?> GetLocalizedAuthorItemsAsync(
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
        if (_multi is null)
        {
            return string.Equals(language, _language, StringComparison.Ordinal)
                ? await GetAuthorItemsAsync(id, page, pageSize, ct).ConfigureAwait(false)
                : null;
        }

        if (_multi.Inner(language) is not { } inner)
        {
            return null;
        }

        var listing = await inner.GetAuthorItemsAsync(id, page, pageSize, ct).ConfigureAwait(false);
        return listing is null
            ? null
            : listing with
            {
                Items = new ListedItems(
                    [.. listing.Items.Paths.Select(p => _multi.Real(language, p))],
                    listing.Items.TotalCount
                ),
            };
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AuthorSummary>> GetLocalizedAuthorsAsync(string language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(language);
        if (_multi is not null)
        {
            return _multi.Inner(language) is { } inner
                ? inner.GetAuthorsAsync(ct)
                : ValueTask.FromResult<IReadOnlyList<AuthorSummary>>([]);
        }

        return string.Equals(language, _language, StringComparison.Ordinal)
            ? GetAuthorsAsync(ct)
            : ValueTask.FromResult<IReadOnlyList<AuthorSummary>>([]);
    }

    // Real content at a term address wins: the term is dropped from the map and not served.
    private void AddTermRoutes()
    {
        bool Taken(string address) => _routes.ContainsKey(address) || _routes.ContainsKey(address.TrimEnd('/'));

        void Serve(string address, RouteResolution route)
        {
            _routes[address] = route;
            _routes[address.TrimEnd('/')] = new RouteRedirect(address, false);
        }

        foreach (var kind in new[] { TermKind.Tag, TermKind.Category })
        {
            var dropped = _terms
                .Terms(kind)
                .Where(t => Taken(TermAddresses.Term(kind, t.Slug)))
                .Select(t => t.Slug)
                .ToList();
            _terms.Remove(kind, dropped);
            foreach (var term in _terms.Terms(kind))
            {
                Serve(TermAddresses.Term(kind, term.Slug), new TermRoute(kind, term.Slug, term.Name));
            }

            if (_terms.Terms(kind).Count > 0 && !Taken(TermAddresses.Overview(kind)))
            {
                Serve(TermAddresses.Overview(kind), new TermOverviewRoute(kind));
            }
        }
    }

    /// <inheritdoc/>
    public ValueTask<TermListing?> GetTermItemsAsync(
        TermKind kind,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetLocalizedTermItemsAsync(kind, _multi.Default.Tag, slug, page, pageSize, ct);
        }

        return ValueTask.FromResult(_terms.Listing(kind, slug, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<TermSummary>> GetTermsAsync(TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetLocalizedTermsAsync(kind, _multi.Default.Tag, ct);
        }

        return ValueTask.FromResult(_terms.Terms(kind));
    }

    private static DateTimeOffset? ToDate(object? value) =>
        value switch
        {
            DateTimeOffset d => d,
            string s
                when DateTimeOffset.TryParse(
                    s,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal,
                    out var parsed
                ) => parsed,
            _ => null,
        };

    private static int? ToOrder(object? value) =>
        value switch
        {
            int n => n,
            string s when int.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var n) => n,
            _ => null,
        };

    /// <inheritdoc/>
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
        if (_multi is not null)
        {
            return GetLocalizedListedItemsAsync(collection, _multi.Default.Tag, folder, sort, page, pageSize, ct);
        }

        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);

        var source = _collections.FirstOrDefault(c => c.Name == collection);
        var matches = _listed
            .Where(i => i.Collection == collection && (folder is not { } f || InFolder(i, f.Value, source!)))
            .ToList();
        var skip = (long)(page - 1) * pageSize;
        var paths =
            skip >= matches.Count
                ? []
                : Sort(matches, sort ?? new ContentSort(ContentSortField.Order, SortDirection.Ascending))
                    .Skip((int)skip)
                    .Take(pageSize)
                    .Select(i => i.Path)
                    .ToList();
        return ValueTask.FromResult(new ListedItems(paths, matches.Count));
    }

    // Folder rule of the content store query: direct pages and the index.md of the folders one level below; a
    // {slug} collection lists every page at any depth for its collection folder only.
    private static bool InFolder(ContentItem item, string folder, RouteSeedSource collection)
    {
        var path = item.Path.Value;
        var slash = path.LastIndexOf('/', StringComparison.Ordinal);
        var name = path[(slash + 1)..];
        if (name.StartsWith('_', StringComparison.Ordinal) || !name.EndsWith(".md", StringComparison.Ordinal))
        {
            return false;
        }

        if (collection.Pattern.Contains("{slug}", StringComparison.Ordinal))
        {
            return folder == collection.Folder;
        }

        var directory = path[..slash];
        if (directory == folder)
        {
            return true;
        }

        var parent = directory.LastIndexOf('/', StringComparison.Ordinal);
        return name == "index.md" && directory != collection.Folder && parent >= 0 && directory[..parent] == folder;
    }

    private static IEnumerable<ContentItem> Sort(List<ContentItem> items, ContentSort sort)
    {
        var descending = sort.Direction == SortDirection.Descending;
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

    private sealed record Claim(
        string Route,
        RouteResolution Result,
        string File,
        string? Permalink = null,
        List<string>? Aliases = null
    );

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetAliasesLanguagesAsync(ct);
        }

        return ValueTask.FromResult<IReadOnlyList<AliasRoute>>(_aliases);
    }

    // Written independently of the flat-file store: valid aliases of the first 32 values, in ordinal order of the
    // files until 10,000 are used; an existing address (served or contested) wins; several pages: not served.
    private void ApplyAliases(List<Claim> claims)
    {
        var wanted = new List<(string Alias, string File)>();
        foreach (var claim in claims.OrderBy(c => c.File, StringComparer.Ordinal))
        {
            if (claim.Aliases is { } aliases && _addresses.ContainsKey(claim.File))
            {
                wanted.AddRange(aliases.Select(a => (a, claim.File)).Take(10_000 - wanted.Count));
            }
        }

        foreach (
            var group in wanted
                .GroupBy(w => w.Alias, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
        )
        {
            var exists =
                _routes.ContainsKey(group.Key)
                || _claims.Any(c => c.Route == group.Key || c.Permalink == group.Key)
                || _movedFiles.Any(m => m.Address == group.Key);
            if (exists || group.Select(g => g.File).Distinct().Count() > 1)
            {
                continue;
            }

            var file = group.First().File;
            var address = _addresses[file];
            _routes[group.Key] = new RouteRedirect(address.Address, address.IsDraft);
            _aliasFiles.Add((group.Key, file));
        }
    }

    private List<string> AliasesOf(object? value)
    {
        var items = value switch
        {
            string s => [s],
            IEnumerable<object?> list => list,
            _ => Enumerable.Empty<object?>(),
        };
        return
        [
            .. items
                .Take(32)
                .Where(IsValidPermalink)
                .Select(i => Normalize((string)i!))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <inheritdoc/>
    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetAddressLanguagesAsync(path, ct);
        }

        return ValueTask.FromResult(_addresses.GetValueOrDefault(path.Value));
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return GetLocalizedOverviewAddressAsync(collection, _multi.Default.Tag, ct);
        }

        ArgumentNullException.ThrowIfNull(collection);

        return ValueTask.FromResult(_overviews.GetValueOrDefault(collection));
    }

    /// <inheritdoc/>
    public async ValueTask<string?> GetLocalizedOverviewAddressAsync(
        string collection,
        string language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(language);

        if (_multi is null)
        {
            return string.Equals(language, _language, StringComparison.Ordinal)
                ? _overviews.GetValueOrDefault(collection)
                : null;
        }

        return
            _multi.Inner(language) is { } inner
            && await inner.GetOverviewAddressAsync(collection, ct).ConfigureAwait(false) is { } address
            ? _multi.Prefixed(_multi.Find(language)!, address)
            : null;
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
        if (_multi is not null)
        {
            return GetListedLanguagesAsync(collection, language, folder, sort, page, pageSize, ct);
        }

        if (string.Equals(language, _language, StringComparison.Ordinal))
        {
            return GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);
        }

        ArgumentNullException.ThrowIfNull(collection);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        return ValueTask.FromResult(new ListedItems([], 0));
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<LanguageVersion>> GetLanguageVersionsAsync(string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(address);
        if (_multi is not null)
        {
            return GetVersionsLanguagesAsync(address, ct);
        }

        IReadOnlyList<LanguageVersion> versions = _routes.GetValueOrDefault(address) is PageRoute page
            ? [new(_language, address, page.IsDraft)]
            : [];
        return ValueTask.FromResult(versions);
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
        if (_multi is not null)
        {
            return _multi.Inner(language) is { } inner
                ? RealTermItemsAsync(inner, kind, language, slug, page, pageSize, ct)
                : ValueTask.FromResult<TermListing?>(null);
        }

        return string.Equals(language, _language, StringComparison.Ordinal)
            ? GetTermItemsAsync(kind, slug, page, pageSize, ct)
            : ValueTask.FromResult<TermListing?>(null);
    }

    private async ValueTask<TermListing?> RealTermItemsAsync(
        InMemoryContentRouteIndex inner,
        TermKind kind,
        string language,
        string slug,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var listing = await inner.GetTermItemsAsync(kind, slug, page, pageSize, ct).ConfigureAwait(false);
        return listing is null
            ? null
            : listing with
            {
                Items = new ListedItems(
                    [.. listing.Items.Paths.Select(p => _multi!.Real(language, p))],
                    listing.Items.TotalCount
                ),
            };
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
        if (_multi is not null)
        {
            return _multi.Inner(language) is { } inner
                ? inner.GetTermsAsync(kind, ct)
                : ValueTask.FromResult<IReadOnlyList<TermSummary>>([]);
        }

        return string.Equals(language, _language, StringComparison.Ordinal)
            ? GetTermsAsync(kind, ct)
            : ValueTask.FromResult<IReadOnlyList<TermSummary>>([]);
    }

    /// <inheritdoc/>
    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            ArgumentNullException.ThrowIfNull(permalink);
            return ValidateLanguagesAsync(path, permalink, ct);
        }

        ArgumentNullException.ThrowIfNull(permalink);

        if (!IsValidPermalink(permalink))
        {
            return ValueTask.FromResult(
                new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.InvalidPermalink,
                    "The permalink is not a valid site-relative path."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("reason", ReasonOf(permalink))),
                }
            );
        }

        return ValueTask.FromResult(
            IsTaken(path, Normalize(permalink))
                ? new PermalinkValidation(
                    false,
                    ContentDiagnosticCodes.PermalinkCollision,
                    "Another item already has this address."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("address", Normalize(permalink))),
                }
                : PermalinkValidation.Valid
        );
    }

    private bool IsTaken(ContentPath path, string address) =>
        _claims.Any(c => c.File != path.Value && (c.Route == address || c.Permalink == address))
        || _movedFiles.Any(m => m.Owner != path.Value && m.Address == address);

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return CollisionsLanguagesAsync(path, permalink, ct);
        }

        var collisions = new List<AddressCollision>();
        var collection = _collections.FirstOrDefault(c =>
            path.Value.StartsWith(c.Folder + "/", StringComparison.Ordinal)
        );
        if (
            collection is not null
            && DerivedRoute(collection, path.Value[(collection.Folder.Length + 1)..]) is { } derived
        )
        {
            var moved = permalink is not null && IsValidPermalink(permalink) ? Normalize(permalink) : null;
            var derivedTaken = moved != derived && IsTaken(path, derived);
            if (derivedTaken)
            {
                collisions.Add(
                    new(
                        derived,
                        ContentDiagnosticCodes.DuplicateRoute,
                        "Another item already has the address of this page; it would not be served."
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("kind", "draft"), ("address", derived)),
                    }
                );
            }

            if (
                moved is not null
                && moved != derived
                && !derivedTaken
                && !IsTaken(path, moved)
                && Name(path.Value) == "index.md"
                && _assetNames.TryGetValue(Dir(path.Value), out var names)
            )
            {
                var prefix = moved == "/" ? string.Empty : moved;
                foreach (var name in names.Order(StringComparer.Ordinal).Take(256))
                {
                    var address = prefix + "/" + name;
                    if (IsValidPermalink(address) && IsTaken(path, address))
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
        if (_multi is not null)
        {
            return UnmovedLanguagesAsync(path, permalink, ct);
        }

        var unmoved = new List<UnmovedFile>();
        var collection = _collections.FirstOrDefault(c =>
            path.Value.StartsWith(c.Folder + "/", StringComparison.Ordinal)
        );
        if (
            collection is not null
            && DerivedRoute(collection, path.Value[(collection.Folder.Length + 1)..]) is { } derived
            && permalink is not null
            && IsValidPermalink(permalink)
            && Normalize(permalink) is var moved
            && moved != derived
            && !IsTaken(path, derived)
            && !IsTaken(path, moved)
            && Name(path.Value) == "index.md"
            && _assetNames.TryGetValue(Dir(path.Value), out var names)
        )
        {
            var prefix = moved == "/" ? string.Empty : moved;
            unmoved.AddRange(
                names
                    .Order(StringComparer.Ordinal)
                    .Take(256)
                    .Where(name => !IsValidPermalink(prefix + "/" + name))
                    .Select(name => new UnmovedFile(name, "its moved address is not a valid address")
                    {
                        ReasonCode = ReasonOf(prefix + "/" + name),
                    })
            );
        }

        return ValueTask.FromResult<IReadOnlyList<UnmovedFile>>(unmoved);
    }

    /// <inheritdoc/>
    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            return ProspectiveLanguagesAsync(path, permalink, ct);
        }

        var collection = _collections.FirstOrDefault(c =>
            path.Value.StartsWith(c.Folder + "/", StringComparison.Ordinal)
        );
        if (collection is null)
        {
            return ValueTask.FromResult<string?>(null);
        }

        var rel = path.Value[(collection.Folder.Length + 1)..];
        if (DerivedRoute(collection, rel) is not { } route)
        {
            return ValueTask.FromResult<string?>(null);
        }

        var address = permalink is not null && IsValidPermalink(permalink) ? Normalize(permalink) : route;
        return ValueTask.FromResult<string?>(Name(rel) == "index.md" && address != "/" ? address + "/" : address);
    }

    // The route a page file claims by its name alone, or null when the file is no page: not Markdown, ignored, a section file.
    private static string? DerivedRoute(RouteSeedSource collection, string rel)
    {
        if (
            !rel.EndsWith(".md", StringComparison.Ordinal)
            || Name(rel) == "_index.md"
            || rel.Split('/').Any(s => s.StartsWith('.', StringComparison.Ordinal))
            || IsPrivate(Name(rel))
        )
        {
            return null;
        }

        var slug = collection.Pattern.Contains("{slug}", StringComparison.Ordinal);
        var name = Name(rel)[..^3];
        var dir = Dir(rel);
        return Fill(
            collection.Pattern,
            name == "index" ? (slug ? Name(dir) : dir)
                : slug ? DatePrefix().Replace(name, string.Empty)
                : dir.Length == 0 ? name
                : dir + "/" + name
        );
    }

    private static string Fill(string pattern, string value) =>
        pattern
            .Replace("{path}", value, StringComparison.Ordinal)
            .Replace("{slug}", value, StringComparison.Ordinal)
            .TrimEnd('/')
            is { Length: > 0 } r
            ? r
            : "/";

    // Everything is decided per URL without a trailing slash; only now folders get their slash and every address gets
    // the other form as a redirect (to the target, when the address already redirects).
    private void MakeFoldersEndWithASlash()
    {
        static string Slash(string address) => address == "/" ? address : address + "/";

        var plain = new Dictionary<string, RouteResolution>(_routes, StringComparer.Ordinal);
        string Form(string address) =>
            plain.GetValueOrDefault(address) switch
            {
                PageRoute page when page.Path.Value.EndsWith("/index.md", StringComparison.Ordinal) => Slash(address),
                SectionOverviewRoute => Slash(address),
                _ => address,
            };

        _routes.Clear();
        foreach (var (address, result) in plain)
        {
            var redirect = result as RouteRedirect;
            var served = redirect is null ? result : new RouteRedirect(Form(redirect.Target), redirect.IsDraft);
            var canonical = redirect is null ? Form(address) : address;
            _routes[canonical] = served;
            if (address != "/" && result is not PageAssetRoute)
            {
                _routes[canonical == address ? Slash(address) : address] = redirect is null
                    ? new RouteRedirect(canonical, result is PageRoute { IsDraft: true })
                    : served;
            }
        }

        foreach (var (file, address) in _addresses.ToList())
        {
            _addresses[file] = file.EndsWith("/index.md", StringComparison.Ordinal)
                ? address with
                {
                    Address = Slash(address.Address),
                }
                : address;
        }

        foreach (var (name, address) in _overviews.ToList())
        {
            _overviews[name] = Slash(address);
        }
    }

    // A permalink is decided against the table before any permalink moved a page; a contested address is not found.
    // The files of a moved page claim <permalink>/<file> like the permalink itself claims its address.
    private void ApplyPermalinks(List<Claim> claims)
    {
        bool Served(Claim c) => _routes.GetValueOrDefault(c.Route) == c.Result;

        foreach (var file in claims.Where(c => c.Result is PageAssetRoute && Served(c)))
        {
            if (!_assetNames.TryGetValue(Dir(file.File), out var names))
            {
                _assetNames[Dir(file.File)] = names = [];
            }

            names.Add(Name(file.File));
        }

        var pages = claims.Where(c => c.Permalink is not null && c.Permalink != c.Route && Served(c)).ToList();
        var wanted = new List<(Claim Page, Claim File, string Target)>();
        foreach (var page in pages.Where(p => p.File.EndsWith("/index.md", StringComparison.Ordinal)))
        {
            var prefix = page.Permalink == "/" ? string.Empty : page.Permalink;
            wanted.AddRange(
                claims
                    .Where(c => c.Result is PageAssetRoute && Served(c) && Dir(c.File) == Dir(page.File))
                    .Select(c => (page, c, prefix + "/" + Name(c.File)))
            );
        }

        // A file name that cannot be part of a valid address is not moved.
        var fits = wanted.Where(w => IsValidPermalink(w.Target)).ToList();
        _movedFiles.AddRange(fits.Select(w => (w.Page.File, w.Target)));
        var claimants = pages
            .Select(p => (Address: p.Permalink!, p.File, IsFile: false))
            .Concat(fits.Select(w => (Address: w.Target, w.File.File, IsFile: true)))
            .ToList();
        var lost = new HashSet<string>();
        foreach (var address in claimants.Select(c => c.Address).Distinct())
        {
            var derived = claims.Where(c => c.Route == address).ToList();
            var here = claimants.Where(c => c.Address == address).ToList();
            if (here.Count == 1 && derived.Count == 0)
            {
                continue;
            }

            _ = _routes.Remove(address);
            lost.UnionWith(here.Select(c => c.File));
            foreach (var d in derived)
            {
                _ = _addresses.Remove(d.File);
            }
        }

        foreach (var claim in pages.Where(p => !lost.Contains(p.File)))
        {
            var page = (PageRoute)claim.Result;
            _routes[claim.Permalink!] = page;
            _addresses[claim.File] = new ContentAddress(claim.Permalink!, page.IsDraft);
            if (_routes.ContainsKey(claim.Route))
            {
                _routes[claim.Route] = new RouteRedirect(claim.Permalink!, page.IsDraft);
            }
        }

        foreach (var (page, file, target) in wanted.Where(w => !lost.Contains(w.Page.File)))
        {
            var asset = (PageAssetRoute)file.Result;
            if (fits.Contains((page, file, target)) && !lost.Contains(file.File))
            {
                _routes[target] = asset;
                if (_routes.ContainsKey(file.Route))
                {
                    _routes[file.Route] = new RouteRedirect(target, asset.IsDraft);
                }
            }
            else
            {
                // The page has moved: the file is not served at its old address either.
                _ = _routes.Remove(file.Route);
            }
        }
    }

    // Independent of the flat-file rules: a permalink is a plain path of unreserved-looking segments.
    private bool IsValidPermalink(object? value) =>
        value is string s
        && s.Length <= 2048
        && (s == "/" || PermalinkShape().IsMatch(Normalize(s)))
        && !s.Split('/').Skip(1).Any(seg => seg is "." or "..")
        && !PercentEscape().IsMatch(s)
        && !s.Any(c =>
            char.IsControl(c)
            || char.IsWhiteSpace(c)
            || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format
        )
        && !_reserved.IsReserved(Normalize(s));

    // The stable reason key (see the reason keys of the diagnostics documentation) of an invalid permalink, found
    // independently of the flat-file rules; only used for the arguments of the draft check.
    private string ReasonOf(string s) =>
        s.Length > 2048 ? "tooLong"
        : s.Length == 0 || s[0] != '/' ? "noLeadingSlash"
        : s.Any(c => c is '\\' or '?' or '#' || char.IsControl(c) || char.IsWhiteSpace(c)) ? "forbiddenCharacter"
        : PercentEscape().IsMatch(s) ? "percentEscape"
        : s.Split('/').Skip(1).Any(seg => seg is "." or "..") ? "dotSegment"
        : s.Length > 1 && Normalize(s)[1..].Split('/').Any(seg => seg.Length == 0) ? "emptySegment"
        : _reserved.IsReserved(Normalize(s)) ? "reserved"
        : "forbiddenCharacter";

    // One trailing slash means the same as none; the root stays.
    private static string Normalize(string s) => s.Length > 1 && s[^1] == '/' ? s[..^1] : s;

    // One leading slash, then non-empty segments without backslash, '?' or '#'.
    [GeneratedRegex(@"^(/[^/\\?#]+)+$")]
    private static partial Regex PermalinkShape();

    [GeneratedRegex("%[0-9a-fA-F]{2}")]
    private static partial Regex PercentEscape();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}-")]
    private static partial Regex DatePrefix();

    /// <inheritdoc/>
    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_multi is not null)
        {
            ArgumentNullException.ThrowIfNull(requestPath);
            return ResolveLanguagesAsync(requestPath, ct);
        }

        ArgumentNullException.ThrowIfNull(requestPath);

        return ValueTask.FromResult(_routes.GetValueOrDefault(requestPath) ?? RouteNotFound.Instance);
    }

    // Every claim is (route, result). A route that appears twice is dropped by the caller.
    private List<Claim> Claims(RouteSeedSource collection, List<RouteSeedFile> allFiles)
    {
        var slug = collection.Pattern.Contains("{slug}", StringComparison.Ordinal);
        var prefix = collection.Folder + "/";
        var files = allFiles
            .Where(f => f.Path.StartsWith(prefix, StringComparison.Ordinal))
            .Select(f => (File: f, Rel: f.Path[prefix.Length..]))
            .Where(f =>
                !f.Rel.Split('/').Any(s => s.StartsWith('.', StringComparison.Ordinal)) && !IsPrivate(Name(f.Rel))
            )
            .ToList();
        var sections = files.Where(f => Name(f.Rel) == "_index.md").ToDictionary(f => Dir(f.Rel), f => f.File);

        string Route(string value) =>
            collection
                .Pattern.Replace("{path}", value, StringComparison.Ordinal)
                .Replace("{slug}", value, StringComparison.Ordinal)
                .TrimEnd('/')
                is { Length: > 0 } r
                ? r
                : "/";

        string PageRoute(string rel) => DerivedRoute(collection, rel)!;

        var pages = files.Where(f => f.Rel.EndsWith(".md", StringComparison.Ordinal) && Name(f.Rel) != "_index.md");
        var result = new List<Claim>();
        var served = new Dictionary<string, (RouteSeedFile File, string Rel)>();
        foreach (var group in pages.GroupBy(p => PageRoute(p.Rel), StringComparer.Ordinal))
        {
            var candidates = group
                .OrderBy(p => Name(p.Rel) == "index.md" ? 0 : 1)
                .ThenBy(p => p.Rel, StringComparer.Ordinal)
                .ToList();
            if (slug && candidates.Count > 1)
            {
                result.AddRange(candidates.Select(c => new Claim(group.Key, RouteNotFound.Instance, c.File.Path)));
                continue;
            }

            var winner = candidates[0];
            served[group.Key] = winner;
            var meta = Merged(winner.File, winner.Rel, sections);
            var draft = IsDraft(meta) || Scheduled(winner.File, meta);
            result.Add(
                new Claim(
                    group.Key,
                    new PageRoute(
                        new ContentPath(winner.File.Path),
                        new ContentId(IdOf(winner.File, meta)),
                        collection.Name,
                        meta,
                        draft,
                        NearestSection(Dir(winner.Rel), sections)
                    ),
                    winner.File.Path,
                    winner.File.FrontMatter.TryGetValue("permalink", out var permalink) && IsValidPermalink(permalink)
                        ? Normalize((string)permalink!)
                        : null,
                    winner.File.FrontMatter.TryGetValue("aliases", out var aliases) ? AliasesOf(aliases) : null
                )
            );

            if (Name(winner.Rel) == "index.md")
            {
                var asset = string.Equals(group.Key, "/", StringComparison.Ordinal) ? string.Empty : group.Key;
                result.AddRange(
                    files
                        .Where(f => !f.Rel.EndsWith(".md", StringComparison.Ordinal) && Dir(f.Rel) == Dir(winner.Rel))
                        .Select(f => new Claim(
                            asset + "/" + Name(f.Rel),
                            new PageAssetRoute(new AssetPath(f.File.Path), draft),
                            f.File.Path
                        ))
                );
            }
        }

        var overviewDirs = served
            .Values.Where(s =>
                !IsDraft(Merged(s.File, s.Rel, sections)) && !Scheduled(s.File, Merged(s.File, s.Rel, sections))
            )
            .SelectMany(s => slug ? [string.Empty] : DirsUp(Dir(s.Rel)))
            .Distinct(StringComparer.Ordinal);
        foreach (var dir in overviewDirs)
        {
            var route = Route(dir);
            if (served.ContainsKey(route))
            {
                continue;
            }

            _ = sections.TryGetValue(dir, out var section);
            var title =
                section is not null && section.FrontMatter.TryGetValue("title", out var t) && t is string text ? text
                : dir.Length == 0 ? collection.Name
                : Capitalize(Name(dir).Replace('-', ' ').Replace('_', ' '));
            result.Add(
                new Claim(
                    route,
                    new SectionOverviewRoute(
                        collection.Name,
                        new ContentPath(slug || dir.Length == 0 ? collection.Folder : collection.Folder + "/" + dir),
                        title,
                        section is null ? null : ToSection(section)
                    ),
                    section?.Path ?? collection.Folder + "/" + dir
                )
            );
        }

        return result;
    }

    private static bool IsPrivate(string name) => name.StartsWith('_', StringComparison.Ordinal) && name != "_index.md";

    private static string Name(string path) => path[(path.LastIndexOf('/', StringComparison.Ordinal) + 1)..];

    private static string Dir(string path) =>
        path.LastIndexOf('/', StringComparison.Ordinal) is var i and >= 0 ? path[..i] : string.Empty;

    private static IEnumerable<string> DirsUp(string dir)
    {
        for (var d = dir; ; d = Dir(d))
        {
            yield return d;
            if (d.Length == 0)
            {
                yield break;
            }
        }
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static RouteSection ToSection(RouteSeedFile file) =>
        new(new ContentPath(file.Path), file.FrontMatter, file.Body);

    private static RouteSection? NearestSection(string dir, Dictionary<string, RouteSeedFile> sections) =>
        DirsUp(dir).Where(sections.ContainsKey).Select(d => ToSection(sections[d])).FirstOrDefault();

    // publishAt counts only with draft: false and only from the page's own front matter; an invalid value hides the
    // page; before the first evaluation (no instant) every scheduled page is hidden.
    private bool Scheduled(RouteSeedFile file, Dictionary<string, object?> meta)
    {
        if (IsDraft(meta) || !file.FrontMatter.TryGetValue("publishAt", out var raw) || raw is null)
        {
            return false;
        }

        if (raw is not string text || !PublishAtRules.TryParse(text, out var instant))
        {
            return true;
        }

        var hidden = _at is not { } at || instant > at;
        _scheduled[file.Path] = (new ContentId(IdOf(file, meta)), hidden);
        if (_at is { } now && instant > now && (_nextDue is not { } next || instant < next))
        {
            _nextDue = instant;
        }

        return hidden;
    }

    /// <inheritdoc/>
    public ValueTask<ReEvaluation> ReEvaluateAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_multi is { } set ? set.ReEvaluate(at) : Evaluate(at));
    }

    /// <inheritdoc/>
    public ValueTask RefreshAsync(CancellationToken cancellationToken)
    {
        // The state is seeded and never read from a store, so there is nothing to bring up to date.
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.CompletedTask;
    }

    private ReEvaluation Evaluate(DateTimeOffset at)
    {
        // The state is rebuilt in place, which is not safe against concurrent reads: nothing that is not scheduled,
        // nothing at an instant that was already evaluated and nothing that stays before the next due instant (no
        // visibility can change then) is rebuilt. Any wake-up of the publishing scheduler evaluates again, so this is
        // what keeps a request that overlaps such an evaluation from reading a state that is being rebuilt.
        if (_scheduled.Count == 0 || _at == at || (_at <= at && at < _nextDue))
        {
            _at = at;
            return new ReEvaluation([], _nextDue);
        }

        Build(at);
        var changed = _scheduled
            .Where(p => _announced.TryGetValue(p.Key, out var before) && before.IsDraft != p.Value.IsDraft)
            .Select(p => new ScheduledChange(p.Value.Id, new ContentPath(p.Key), !p.Value.IsDraft))
            .ToList();
        _announced = _scheduled;
        return new ReEvaluation(changed, _nextDue);
    }

    private static bool IsDraft(Dictionary<string, object?> meta) => meta.TryGetValue("draft", out var d) && d is true;

    private static Guid IdOf(RouteSeedFile file, Dictionary<string, object?> meta) =>
        meta.TryGetValue("id", out var id) && id is string text && Guid.TryParse(text, out var guid)
            ? guid
            : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(file.Path))[..16]);

    // Section cascades from the root down, a nearer section wins, the page's own front matter wins over all.
    private static Dictionary<string, object?> Merged(
        RouteSeedFile page,
        string rel,
        Dictionary<string, RouteSeedFile> sections
    )
    {
        var meta = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var dir in DirsUp(Dir(rel)).Reverse())
        {
            if (
                sections.TryGetValue(dir, out var section)
                && section.FrontMatter.TryGetValue("cascade", out var cascade)
                && cascade is IDictionary map
            )
            {
                foreach (DictionaryEntry entry in map)
                {
                    meta[(string)entry.Key] = entry.Value;
                }
            }
        }

        foreach (var (key, value) in page.FrontMatter)
        {
            meta[key] = value;
        }

        return meta;
    }
}
