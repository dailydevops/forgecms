namespace NetEvolve.ForgeCMS.ReadingAids;

using System.Collections.Concurrent;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Holds the <see cref="CollectionSnapshot"/> of every collection and language that was asked for, built on first use
/// and dropped as a whole on the next content or configuration change. The members are the posts the route index lists
/// publicly (so a draft, a scheduled post and one in review never appear); the store adds titles and front matter.
/// </summary>
internal sealed class ReadingAidsCache
{
    // The builds, and next to them the results of the builds that finished; both are dropped together.
    private sealed class State
    {
        internal ConcurrentDictionary<(string Collection, string Language), Task<CollectionSnapshot>> Builds { get; } =
            new();

        internal ConcurrentDictionary<(string Collection, string Language), CollectionSnapshot> Built { get; } = new();
    }

    private State _state = new();

    /// <summary>Drops every snapshot; the next request builds them again.</summary>
    internal void Clear() => Interlocked.Exchange(ref _state, new());

    /// <summary>Gets the snapshot when it is already built successfully, otherwise <see langword="null"/>; never builds.</summary>
    internal CollectionSnapshot? TryGetBuilt(string collectionName, string? language) =>
        _state.Built.TryGetValue((collectionName, language ?? string.Empty), out var snapshot) ? snapshot : null;

    internal Task<CollectionSnapshot> GetAsync(
        IContentStore store,
        IContentRouteIndex index,
        CollectionDefinition? collection,
        string collectionName,
        string? language
    )
    {
        var state = _state;
        var snapshots = state.Builds;
        var key = (collectionName, language ?? string.Empty);
        // The build is bounded (at most 5,000 posts) and shared by all requests, so it does not depend on the token of
        // the request that happens to start it. Two requests that start it at the same moment both build; one result wins.
        return snapshots.GetOrAdd(key, k =>
        {
            var build = BuildAndRecordAsync(state, k, store, index, collection, language, CancellationToken.None);
            // A failed build is not kept: the next request tries again.
            _ = build.ContinueWith(
                t => snapshots.TryRemove(new KeyValuePair<(string, string), Task<CollectionSnapshot>>(k, t)),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return build;
        });
    }

    private static async Task<CollectionSnapshot> BuildAndRecordAsync(
        State state,
        (string Collection, string Language) key,
        IContentStore store,
        IContentRouteIndex index,
        CollectionDefinition? collection,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var snapshot = await BuildAsync(store, index, collection, key.Collection, language, ct).ConfigureAwait(false);
        state.Built[key] = snapshot;
        return snapshot;
    }

    private static async Task<CollectionSnapshot> BuildAsync(
        IContentStore store,
        IContentRouteIndex index,
        CollectionDefinition? collection,
        string name,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var sort = new ContentSort(collection?.Sort?.Field ?? ContentSortField.Order, SortDirection.Ascending);
        var paths = new List<ContentPath>();
        var total = int.MaxValue;
        for (var page = 1; paths.Count < total; page++)
        {
            var listed = language is null
                ? await index
                    .GetListedItemsAsync(name, null, sort, page, ReadingAidLimits.ListingPageSize, ct)
                    .ConfigureAwait(false)
                : await index
                    .GetLocalizedListedItemsAsync(
                        name,
                        language,
                        null,
                        sort,
                        page,
                        ReadingAidLimits.ListingPageSize,
                        ct
                    )
                    .ConfigureAwait(false);
            total = listed.TotalCount;
            if (total > ReadingAidLimits.MaxPostsPerCollection)
            {
                return CollectionSnapshot.TooLarge;
            }

            if (listed.Paths.Count == 0)
            {
                break;
            }

            paths.AddRange(listed.Paths);
        }

        var items = await ReadItemsAsync(store, name, language, sort, paths, ct).ConfigureAwait(false);
        var members = new List<CollectionMember>(paths.Count);
        foreach (var path in paths)
        {
            // An item the store no longer has (the index is a moment behind) or without an address is left out.
            if (!items.TryGetValue(path, out var item))
            {
                continue;
            }

            var address = await index.GetAddressAsync(path, ct).ConfigureAwait(false);
            if (address is null or { IsDraft: true })
            {
                continue;
            }

            var series = ReadingAidFields.Series(item.Metadata);
            members.Add(
                new CollectionMember(
                    path,
                    item.Title,
                    new Uri(AddressEncoder.Path(address.Address), UriKind.Relative),
                    item.Date,
                    series.Name,
                    series.Order,
                    item.Metadata.TryGetValue("summary", out var summary) && summary is string text
                        ? text
                        : string.Empty,
                    item.Draft,
                    item.Collection
                )
            );
        }

        return CollectionSnapshot.Of(members);
    }

    private static async Task<Dictionary<ContentPath, ContentItem>> ReadItemsAsync(
        IContentStore store,
        string collection,
        string? language,
        ContentSort sort,
        List<ContentPath> wanted,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var set = wanted.ToHashSet();
        var found = new Dictionary<ContentPath, ContentItem>(set.Count);
        for (var page = 1; found.Count < set.Count; page++)
        {
            var result = await store
                .QueryAsync(
                    new ContentQuery(
                        collection,
                        ReadingAidLimits.QueryPageSize,
                        IncludeDrafts: false,
                        Sort: sort,
                        Page: page,
                        Language: language
                    ),
                    ct
                )
                .ConfigureAwait(false);
            foreach (var item in result.Items.Where(i => set.Contains(i.Path)))
            {
                found[item.Path] = item;
            }

            if (result.Items.Count < ReadingAidLimits.QueryPageSize)
            {
                break;
            }
        }

        return found;
    }
}
