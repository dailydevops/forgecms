namespace NetEvolve.ForgeCMS.Tests.Contracts.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Thread-safe in-memory <see cref="IContentRevisionStore"/> for tests. <see cref="InMemoryContentStore"/> feeds it
/// through <see cref="Capture"/> and <see cref="Remove"/>; it keeps at most <c>maxRevisions</c> per path, pruning the oldest.
/// </summary>
public sealed class InMemoryContentRevisionStore : IContentRevisionStore
{
    private readonly Dictionary<ContentPath, List<ContentRevision>> _revisions = [];
    private readonly Lock _gate = new();
    private readonly int _maxRevisions;

    /// <summary>Initializes a new instance of the <see cref="InMemoryContentRevisionStore"/> class.</summary>
    /// <param name="maxRevisions">The retention limit per item; at least 1.</param>
    public InMemoryContentRevisionStore(int maxRevisions = 20)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRevisions, 1);
        _maxRevisions = maxRevisions;
    }

    /// <inheritdoc/>
    public ValueTask<PagedResult<ContentRevisionSummary>> ListAsync(
        ContentPath path,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        ContentRevision[] all;
        lock (_gate)
        {
            all = _revisions.TryGetValue(path, out var list) ? [.. list] : [];
        }

        // Insertion order is the tie-break, so the newest entry is the last one; the sort is stable.
        var items = all.Reverse()
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ContentRevisionSummary(r.Id, r.Path, r.CreatedAt, r.AuthorId))
            .ToList();
        return ValueTask.FromResult(new PagedResult<ContentRevisionSummary>(items, all.Length, page, pageSize));
    }

    /// <inheritdoc/>
    public ValueTask<ContentRevision?> GetAsync(ContentPath path, string revisionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return ValueTask.FromResult(
                _revisions.TryGetValue(path, out var list)
                    ? list.Find(r => string.Equals(r.Id, revisionId, StringComparison.Ordinal))
                    : null
            );
        }
    }

    /// <summary>Records the state after a successful save and prunes the oldest revisions beyond the limit.</summary>
    /// <param name="saved">The saved item.</param>
    public void Capture(ContentItem saved)
    {
        ArgumentNullException.ThrowIfNull(saved);

        lock (_gate)
        {
            if (!_revisions.TryGetValue(saved.Path, out var list))
            {
                _revisions[saved.Path] = list = [];
            }

            list.Add(
                new ContentRevision(
                    Guid.NewGuid().ToString("N"),
                    saved.Path,
                    saved,
                    DateTimeOffset.UtcNow,
                    saved.LastModifiedById
                )
            );
            if (list.Count > _maxRevisions)
            {
                list.RemoveRange(0, list.Count - _maxRevisions);
            }
        }
    }

    /// <summary>Removes all revisions of a deleted item.</summary>
    /// <param name="path">The item path.</param>
    public void Remove(ContentPath path)
    {
        lock (_gate)
        {
            _ = _revisions.Remove(path);
        }
    }
}
