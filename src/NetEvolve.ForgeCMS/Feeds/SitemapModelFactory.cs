namespace NetEvolve.ForgeCMS.Feeds;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Builds the model of the sitemap in a fixed order: the home page (if <c>/</c> answers), the overviews of the collections, the section overviews, every published item
/// (collection by collection, in the order of the index), the term overviews and the first page of every term. Visibility
/// comes only from the route index. Enumeration stops as soon as the bound is reached.
/// </summary>
internal static partial class SitemapModelFactory
{
    internal const string Address = "/sitemap.xml";
    internal const string DiagnosticsOwner = "core.sitemap";

    private const int PageSize = CollectionDefinition.MaxPageSize;

    internal static async ValueTask<ForgeModel> CreateAsync(IServiceProvider services, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = services.GetRequiredService<ISiteConfigurationProvider>().Current;
        var index = services.GetRequiredService<IContentRouteIndex>();
        var store = services.GetRequiredService<IContentStore>();
        var limits = services.GetRequiredService<SitemapLimits>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("NetEvolve.ForgeCMS.Feeds.Sitemap");
        var list = new Entries(site, limits.MaxAddresses);

        await FillAsync(site, index, store, list, ct).ConfigureAwait(false);
        // The protocol wants at least one address: a site with nothing at all still names its root.
        if (list.IsEmpty)
        {
            _ = list.Add("/", null);
        }

        if (list.TooLong > 0)
        {
            LogTooLong(logger, list.TooLong, SitemapLimits.MaxAddressLength, LogText.Clean(list.FirstTooLong));
        }

        if (list.Truncated)
        {
            LogTruncated(logger, limits.MaxAddresses);
        }

        Report(services.GetService<IContentDiagnosticsSink>(), list.Truncated, limits.MaxAddresses);
        return new SitemapModel(list.Result());
    }

    private static async ValueTask FillAsync(
        SiteConfiguration site,
        IContentRouteIndex index,
        IContentStore store,
        Entries list,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        // The default language completely, then every further language in configured order with the same structure;
        // when the bound cuts, the later languages drop out first.
        if (!await FillLanguageAsync(site, null, index, store, list, ct).ConfigureAwait(false))
        {
            return;
        }

        if (!site.IsMultilingual)
        {
            return;
        }

        foreach (var language in site.Languages.Where(l => !LanguageAddresses.IsDefault(site, l)))
        {
            if (!await FillLanguageAsync(site, language, index, store, list, ct).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    // One language: the start page, the overviews, the section overviews, the published items, the terms and the authors. A language other than the default names only what it has of its own; fallback pages are never named.
    private static async ValueTask<bool> FillLanguageAsync(
        SiteConfiguration site,
        SiteLanguage? language,
        IContentRouteIndex index,
        IContentStore store,
        Entries list,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        string Local(string address) => language is null ? address : LanguageAddresses.Prefixed(language.Tag, address);

        // The start page only when it answers: without a published page or an overview there, "/" is a 404.
        if (
            await index.ResolveAsync(Local("/"), ct).ConfigureAwait(false)
                is SectionOverviewRoute
                    or PageRoute { IsDraft: false }
            && !list.Add(Local("/"), null)
        )
        {
            return false;
        }

        foreach (var collection in site.Collections)
        {
            var overview = language is null
                ? await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false)
                : await index.GetLocalizedOverviewAddressAsync(collection.Name, language.Tag, ct).ConfigureAwait(false);
            if (
                overview is not null
                && await index.ResolveAsync(overview, ct).ConfigureAwait(false)
                    is SectionOverviewRoute
                        or PageRoute { IsDraft: false }
                && !list.Add(overview, null)
            )
            {
                return false;
            }
        }

        // Only the overviews the route index confirms, first page only; the same enumeration as the static export.
        foreach (var collection in site.Collections)
        {
            var root = language is null
                ? await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false)
                : await index.GetLocalizedOverviewAddressAsync(collection.Name, language.Tag, ct).ConfigureAwait(false);
            foreach (
                var address in await SectionOverviews
                    .ListAsync(site, index, collection, language, root, ct)
                    .ConfigureAwait(false)
            )
            {
                if (!list.Add(address, null))
                {
                    return false;
                }
            }
        }

        foreach (var collection in site.Collections)
        {
            for (var page = 1; ; page++)
            {
                ct.ThrowIfCancellationRequested();
                var listed = language is null
                    ? await index
                        .GetListedItemsAsync(collection.Name, null, null, page, PageSize, ct)
                        .ConfigureAwait(false)
                    : await index
                        .GetLocalizedListedItemsAsync(collection.Name, language.Tag, null, null, page, PageSize, ct)
                        .ConfigureAwait(false);
                foreach (var path in listed.Paths)
                {
                    var address = await index.GetAddressAsync(path, ct).ConfigureAwait(false);
                    if (address is not { IsDraft: false })
                    {
                        continue;
                    }

                    var item = await store.GetAsync(path, ct).ConfigureAwait(false);
                    var modified = item is null ? null : FeedAddresses.Updated(item.Metadata) ?? item.Date;
                    if (!list.Add(address.Address, modified))
                    {
                        return false;
                    }
                }

                if (page * PageSize >= listed.TotalCount)
                {
                    break;
                }
            }
        }

        foreach (var kind in new[] { TermKind.Tag, TermKind.Category })
        {
            var terms = language is null
                ? await index.GetTermsAsync(kind, ct).ConfigureAwait(false)
                : await index.GetLocalizedTermsAsync(kind, language.Tag, ct).ConfigureAwait(false);
            if (
                await index.ResolveAsync(Local(TermAddresses.Overview(kind)), ct).ConfigureAwait(false)
                    is TermOverviewRoute
                && !list.Add(Local(TermAddresses.Overview(kind)), null)
            )
            {
                return false;
            }

            foreach (var term in terms)
            {
                if (!list.Add(Local(TermAddresses.Term(kind, term.Slug)), null))
                {
                    return false;
                }
            }
        }

        var authors = language is null
            ? await index.GetAuthorsAsync(ct).ConfigureAwait(false)
            : await index.GetLocalizedAuthorsAsync(language.Tag, ct).ConfigureAwait(false);
        if (
            authors.Count > 0
            && await index.ResolveAsync(Local(AuthorAddresses.Overview), ct).ConfigureAwait(false)
                is AuthorOverviewRoute
            && !list.Add(Local(AuthorAddresses.Overview), null)
        )
        {
            return false;
        }

        foreach (var author in authors)
        {
            if (!list.Add(Local(AuthorAddresses.Author(author.Id)), null))
            {
                return false;
            }
        }

        return true;
    }

    private static void Report(IContentDiagnosticsSink? sink, bool truncated, int limit)
    {
        if (sink is null)
        {
            return;
        }

        List<ContentDiagnosticEntry> entries = [];
        if (truncated)
        {
            entries.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.SitemapTruncated,
                    Address,
                    null,
                    null,
                    $"The site has more than {limit} addresses; the sitemap lists the first {limit}."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("limit", limit.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    ),
                }
            );
        }

        // Replaced on every build, so the entry goes when the site is small enough again.
        sink.ReplaceForSource(DiagnosticsOwner, Address, entries);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The sitemap lists only the first {Limit} addresses; the site has more."
    )]
    private static partial void LogTruncated(ILogger logger, int limit);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "{Count} address(es) longer than {Max} characters are left out of the sitemap; the first is '{First}'."
    )]
    private static partial void LogTooLong(ILogger logger, int count, int max, string first);

    /// <summary>The addresses collected so far: unique, in the order they were added, at most the bound.</summary>
    private sealed class Entries(SiteConfiguration site, int max)
    {
        private readonly List<(string Url, DateTimeOffset? Modified)> _list = [];
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

        internal bool IsEmpty => _list.Count == 0;

        internal bool Truncated { get; private set; }

        internal int TooLong { get; private set; }

        internal string FirstTooLong { get; private set; } = string.Empty;

        /// <summary>Adds an address; <see langword="false"/> means the bound is reached and enumeration should stop.</summary>
        internal bool Add(string address, DateTimeOffset? modified)
        {
            var url = FeedAddresses.Absolute(site, address);
            if (url is null)
            {
                return true;
            }

            if (url.Length > SitemapLimits.MaxAddressLength)
            {
                if (TooLong++ == 0)
                {
                    FirstTooLong = address;
                }

                return true;
            }

            if (_seen.TryGetValue(url, out var at))
            {
                // The first mention wins, but it may learn a modification date from a later one.
                if (_list[at].Modified is null && modified is not null)
                {
                    _list[at] = (url, modified);
                }

                return true;
            }

            if (_list.Count >= max)
            {
                Truncated = true;
                return false;
            }

            _seen[url] = _list.Count;
            _list.Add((url, modified));
            return true;
        }

        internal List<SitemapEntry> Result() =>
            [.. _list.Select(e => new SitemapEntry(new Uri(e.Url, UriKind.Absolute), e.Modified))];
    }
}
