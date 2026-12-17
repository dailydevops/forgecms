namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Thread-safe in-memory <see cref="IContentStore"/> for tests. Versions are random GUID tokens.
/// Sorting follows the <see cref="IContentStore"/> contract rules (ties by path, missing values last, case-insensitive titles).
/// </summary>
public sealed class InMemoryContentStore : IContentStore
{
    private readonly Dictionary<ContentPath, ContentItem> _items = [];
    private readonly Lock _gate = new();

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
                .. _items.Values.Where(i => i.Collection == query.Collection && (query.IncludeDrafts || !i.Draft)),
            ];
        }

        var sorted = Sort(matches, query.Sort);
        var items = sorted.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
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

            var saved = item with { Version = new ContentVersion(Guid.NewGuid().ToString("N")) };
            _items[item.Path] = saved;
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
            return ValueTask.CompletedTask;
        }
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
