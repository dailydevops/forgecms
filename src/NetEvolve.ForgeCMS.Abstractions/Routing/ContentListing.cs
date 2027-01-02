namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>The folder filter and the order of a listing, shared by the stores and the route index.</summary>
internal static class ContentListing
{
    /// <summary>Whether a page lies in a folder listing; the path is language-neutral.</summary>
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

        // The index page of the collection folder is no sub-folder page of the folder above it.
        var parent = directory.LastIndexOf('/', StringComparison.Ordinal);
        return name == "index.md" && directory != collection.Folder && directory[..Math.Max(parent, 0)] == folder;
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
