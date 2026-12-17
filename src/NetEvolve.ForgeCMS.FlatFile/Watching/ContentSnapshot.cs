namespace NetEvolve.ForgeCMS.FlatFile.Watching;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;

/// <summary>The content of the stores as the public query sees it (drafts included), and the difference of two such pictures.</summary>
internal static class ContentSnapshot
{
    private const int PageSize = 500;

    /// <summary>Reads every item of the given collections through <see cref="IContentStore.QueryAsync"/>.</summary>
    public static async Task<Dictionary<string, ContentItem>> TakeAsync(
        IContentStore store,
        IEnumerable<string> collections,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var items = new Dictionary<string, ContentItem>(StringComparer.Ordinal);
        foreach (var collection in collections)
        {
            var page = 1;
            PagedResult<ContentItem> result;
            do
            {
                result = await store
                    .QueryAsync(new ContentQuery(collection, PageSize, IncludeDrafts: true, Page: page++), ct)
                    .ConfigureAwait(false);
                foreach (var item in result.Items)
                {
                    items[item.Path.Value] = item;
                }
            } while (result.Items.Count == PageSize);
        }

        return items;
    }

    /// <summary>Compares two pictures by path and version. A rename is a deleted and a created path.</summary>
    public static List<(ChangeKind Kind, ContentItem Item)> Diff(
        Dictionary<string, ContentItem> before,
        Dictionary<string, ContentItem> after
    )
    {
        var changes = new List<(ChangeKind, ContentItem)>();
        foreach (var (path, item) in after.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!before.TryGetValue(path, out var old))
            {
                changes.Add((ChangeKind.Created, item));
            }
            else if (old.Version != item.Version || old.Collection != item.Collection)
            {
                changes.Add((ChangeKind.Updated, item));
            }
        }

        changes.AddRange(
            before
                .Where(p => !after.ContainsKey(p.Key))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => (ChangeKind.Deleted, p.Value))
        );
        return changes;
    }
}
