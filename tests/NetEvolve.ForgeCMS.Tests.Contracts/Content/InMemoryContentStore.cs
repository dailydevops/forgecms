namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Thread-safe in-memory <see cref="IContentStore"/> for tests. Versions are random GUID tokens.
/// Sorting follows the <see cref="IContentStore"/> contract rules (ties by path, missing values last, case-insensitive titles).
/// Query results carry an empty <see cref="ContentItem.Body"/>, the strictest behavior the contract allows.
/// </summary>
public sealed class InMemoryContentStore : IContentStore
{
    private readonly Dictionary<ContentPath, ContentItem> _items = [];
    private readonly Lock _gate = new();
    private readonly HashSet<string> _slugCollections;
    private readonly Dictionary<string, string> _collectionFolders;
    private readonly InMemoryContentRevisionStore? _revisions;

    /// <summary>Initializes a new instance of the <see cref="InMemoryContentStore"/> class.</summary>
    /// <param name="slugCollections">
    /// The collections with a <c>{slug}</c> URL pattern. Their folder filter lists every page of the collection
    /// (see <see cref="ContentQuery"/>); all other collections use the <c>{path}</c> rules. The collection folder of a
    /// <c>{slug}</c> collection is the first segment of an item path.
    /// </param>
    /// <param name="revisions">When set, the store records a revision per save and removes them on delete.</param>
    /// <param name="collectionFolders">The folders of nested <c>{path}</c> collections, by collection name.</param>
    public InMemoryContentStore(
        IEnumerable<string>? slugCollections = null,
        InMemoryContentRevisionStore? revisions = null,
        Dictionary<string, string>? collectionFolders = null
    )
    {
        _slugCollections = [.. slugCollections ?? []];
        _revisions = revisions;
        _collectionFolders = collectionFolders ?? [];
    }

    /// <inheritdoc/>
    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return ValueTask.FromResult(_items.GetValueOrDefault(path));
        }
    }

    /// <inheritdoc/>
    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(query);

        List<ContentItem> matches;
        lock (_gate)
        {
            matches =
            [
                .. _items.Values.Where(i =>
                    i.Collection == query.Collection
                    && (query.Language is null || string.Equals(i.Language, query.Language, StringComparison.Ordinal))
                    && (query.IncludeDrafts || !i.Draft)
                    && (query.OwnerId is null || string.Equals(i.OwnerId, query.OwnerId, StringComparison.Ordinal))
                    && (query.Folder is not { } folder || InFolder(i, folder.Value))
                ),
            ];
        }

        var sorted = Sort(matches, query.Sort);
        var items = sorted
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(i => i with { Body = string.Empty })
            .ToList();
        return ValueTask.FromResult(new PagedResult<ContentItem>(items, matches.Count, query.Page, query.PageSize));
    }

    /// <inheritdoc/>
    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(item);

        if (item.Version != expectedVersion)
        {
            throw new ArgumentException("item.Version must equal expectedVersion.", nameof(item));
        }

        var page = Page(item.Path.Value);

        lock (_gate)
        {
            if (!_items.TryGetValue(item.Path, out var stored))
            {
                if (expectedVersion is not null)
                {
                    throw new ContentNotFoundException(item.Path);
                }
            }
            else if (stored.Version != expectedVersion)
            {
                throw new ContentConflictException(item.Path);
            }

            if (_items.Keys.Any(other => other != item.Path && Page(other.Value) == page))
            {
                throw new ContentConflictException(item.Path);
            }

            var saved = item with { Version = new ContentVersion(Guid.NewGuid().ToString("N")) };
            _items[item.Path] = saved;
            _revisions?.Capture(saved);
            return ValueTask.FromResult(saved);
        }
    }

    /// <inheritdoc/>
    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (!_items.TryGetValue(path, out var stored))
            {
                throw new ContentNotFoundException(path);
            }

            if (stored.Version != expectedVersion)
            {
                throw new ContentConflictException(path);
            }

            _ = _items.Remove(path);
            _revisions?.Remove(path);
            return ValueTask.CompletedTask;
        }
    }

    private bool InFolder(ContentItem item, string folder)
    {
        var path = Neutral(item.Path.Value);
        var slash = path.LastIndexOf('/', StringComparison.Ordinal);
        var name = path[(slash + 1)..];
        if (name.StartsWith('_', StringComparison.Ordinal) || !name.EndsWith(".md", StringComparison.Ordinal))
        {
            return false;
        }

        if (_slugCollections.Contains(item.Collection))
        {
            var first = path.IndexOf('/', StringComparison.Ordinal);
            return first >= 0 && folder == path[..first];
        }

        var directory = slash < 0 ? string.Empty : path[..slash];
        if (directory == folder)
        {
            return true;
        }

        var parent = directory.LastIndexOf('/', StringComparison.Ordinal);
        return name == "index.md"
            && directory != _collectionFolders.GetValueOrDefault(item.Collection)
            && parent >= 0
            && directory[..parent] == folder;
    }

    // The language and page a path claims; a path whose language folder and suffix disagree claims none.
    private static (string Language, string Neutral) Page(string path)
    {
        var neutral = Neutral(path);
        var folder =
            path.StartsWith("en/", StringComparison.Ordinal) ? "en"
            : path.StartsWith("de/", StringComparison.Ordinal) ? "de"
            : null;
        var suffix =
            path.EndsWith(".en.md", StringComparison.Ordinal) ? "en"
            : path.EndsWith(".de.md", StringComparison.Ordinal) ? "de"
            : null;
        return folder is not null && suffix is not null && folder != suffix
            ? throw new ArgumentException($"'{path}' has two languages.", nameof(path))
            : (suffix ?? folder ?? "en", neutral);
    }

    // The language neutral path for the languages of the contract suite: without language folder and suffix.
    private static string Neutral(string path)
    {
        if (path.StartsWith("en/", StringComparison.Ordinal) || path.StartsWith("de/", StringComparison.Ordinal))
        {
            path = path[3..];
        }

        return path.EndsWith(".en.md", StringComparison.Ordinal) || path.EndsWith(".de.md", StringComparison.Ordinal)
            ? path[..^6] + ".md"
            : path;
    }

    private static IEnumerable<ContentItem> Sort(List<ContentItem> items, ContentSort sort)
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
