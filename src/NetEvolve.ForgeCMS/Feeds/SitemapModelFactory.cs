namespace NetEvolve.ForgeCMS.Feeds;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Builds the model of the sitemap in a fixed order: the home page, the overviews of the collections, every published item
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
        _ = list.Add("/", null);
        foreach (var collection in site.Collections)
        {
            var overview = await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false);
            if (
                overview is not null
                && await index.ResolveAsync(overview, ct).ConfigureAwait(false)
                    is SectionOverviewRoute
                        or PageRoute { IsDraft: false }
                && !list.Add(overview, null)
            )
            {
                return;
            }
        }

        foreach (var collection in site.Collections)
        {
            for (var page = 1; ; page++)
            {
                ct.ThrowIfCancellationRequested();
                var listed = await index
                    .GetListedItemsAsync(collection.Name, null, null, page, PageSize, ct)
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
                        return;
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
            var terms = await index.GetTermsAsync(kind, ct).ConfigureAwait(false);
            if (
                await index.ResolveAsync(TermAddresses.Overview(kind), ct).ConfigureAwait(false) is TermOverviewRoute
                && !list.Add(TermAddresses.Overview(kind), null)
            )
            {
                return;
            }

            foreach (var term in terms)
            {
                if (!list.Add(TermAddresses.Term(kind, term.Slug), null))
                {
                    return;
                }
            }
        }

        var authors = await index.GetAuthorsAsync(ct).ConfigureAwait(false);
        if (
            authors.Count > 0
            && await index.ResolveAsync(AuthorAddresses.Overview, ct).ConfigureAwait(false) is AuthorOverviewRoute
            && !list.Add(AuthorAddresses.Overview, null)
        )
        {
            return;
        }

        foreach (var author in authors)
        {
            if (!list.Add(AuthorAddresses.Author(author.Id), null))
            {
                return;
            }
        }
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
