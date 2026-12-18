namespace NetEvolve.ForgeCMS.Feeds;

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Builds the model of the site-wide feeds: the newest published, dated items of every collection. Visibility comes only
/// from the route index (<see cref="IContentRouteIndex"/>); nothing here decides what a visitor may see.
/// </summary>
internal static class FeedModelFactory
{
    internal const int MaxSummaryLength = 500;

    // Items are read in pages of the largest size the index accepts.
    private const int PageSize = CollectionDefinition.MaxPageSize;

    // ponytail: a collection is scanned for at most this many items; only a collection with more than this many items of
    // exactly the date of the last entry can make the choice among them depend on the file path. Raise if that matters.
    private const int MaxScanPerCollection = 1000;

    private static readonly ContentSort NewestFirst = new(ContentSortField.Date, SortDirection.Descending);

    internal static async ValueTask<ForgeModel> CreateAsync(
        IServiceProvider services,
        FeedFormat format,
        string address,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var site = services.GetRequiredService<ISiteConfigurationProvider>().Current;
        var index = services.GetRequiredService<IContentRouteIndex>();
        var store = services.GetRequiredService<IContentStore>();
        var count = services.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.FeedEntryCount;

        var found = new List<(string Address, ContentItem Item)>();
        foreach (var collection in site.Collections)
        {
            await CollectAsync(collection.Name, count, index, store, found, ct).ConfigureAwait(false);
        }

        var entries = new List<FeedEntry>(count);
        foreach (
            var (itemAddress, item) in found
                .OrderByDescending(f => f.Item.Date)
                .ThenBy(f => f.Address, StringComparer.Ordinal)
        )
        {
            if (entries.Count == count)
            {
                break;
            }

            if (FeedAddresses.Absolute(site, itemAddress) is { } url)
            {
                entries.Add(new FeedEntry(new Uri(url, UriKind.Absolute), item.Title, item.Date!.Value, Summary(item)));
            }
        }

        // No clock: the feed is as new as its newest entry; an empty feed is as old as the epoch.
        var siteUrl = new Uri(FeedAddresses.Absolute(site, "/")!, UriKind.Absolute);
        var feedUrl = new Uri(FeedAddresses.Absolute(site, address)!, UriKind.Absolute);
        return new FeedModel(
            format,
            site.Title,
            siteUrl,
            feedUrl,
            site.Language,
            entries.Count == 0 ? DateTimeOffset.UnixEpoch : entries[0].Published,
            entries
        );
    }

    // Reads the collection newest first (items without a date come last in every index) until the entries that can
    // still make the list are complete: that is, up to the count and then every further item of the same date.
    private static async ValueTask CollectAsync(
        string collection,
        int count,
        IContentRouteIndex index,
        IContentStore store,
        List<(string Address, ContentItem Item)> found,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var own = new List<(string Address, ContentItem Item)>();
        var scanned = 0;
        for (var page = 1; ; page++)
        {
            ct.ThrowIfCancellationRequested();
            var listed = await index
                .GetListedItemsAsync(collection, null, NewestFirst, page, PageSize, ct)
                .ConfigureAwait(false);
            foreach (var path in listed.Paths)
            {
                scanned++;
                var item = await store.GetAsync(path, ct).ConfigureAwait(false);
                if (item?.Date is not { } date)
                {
                    if (item is not null)
                    {
                        found.AddRange(own);
                        return;
                    }

                    continue;
                }

                if (own.Count >= count && date < own[count - 1].Item.Date)
                {
                    found.AddRange(own);
                    return;
                }

                var address = await index.GetAddressAsync(path, ct).ConfigureAwait(false);
                if (address is { IsDraft: false })
                {
                    own.Add((address.Address, item));
                }
            }

            if (page * PageSize >= listed.TotalCount || scanned >= MaxScanPerCollection)
            {
                found.AddRange(own);
                return;
            }
        }
    }

    // Only the front matter key "summary", as plain text; it is never derived from the body.
    private static string Summary(ContentItem item)
    {
        if (
            !item.Metadata.TryGetValue("summary", out var value)
            || value is not string text
            || string.IsNullOrWhiteSpace(text)
        )
        {
            return string.Empty;
        }

        if (text.Length <= MaxSummaryLength)
        {
            return text;
        }

        var end = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext() && elements.ElementIndex + ((string)elements.Current).Length <= MaxSummaryLength)
        {
            end = elements.ElementIndex + ((string)elements.Current).Length;
        }

        return text[..end];
    }
}
