namespace NetEvolve.ForgeCMS.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>
/// Keeps the newest entries in memory; older ones are dropped once the capacity is reached. It has no durable log:
/// it serves tests and hosts without a durable store.
/// </summary>
internal sealed class InMemoryAuditStore(int capacity = InMemoryAuditStore.DefaultCapacity) : IAuditStore
{
    internal const int DefaultCapacity = 10_000;

    private readonly int _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
    private readonly Lock _gate = new();
    private readonly LinkedList<AuditEntry> _entries = new();

    public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _ = _entries.AddFirst(entry);
            if (_entries.Count > _capacity)
            {
                _entries.RemoveLast();
            }
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        List<AuditEntry> window;
        lock (_gate)
        {
            // One more than the page tells whether older entries follow.
            window = [.. _entries.Where(e => Matches(e, query)).Skip(query.Skip).Take(query.PageSize + 1)];
        }

        var hasMore = window.Count > query.PageSize;
        return ValueTask.FromResult(new AuditPage(hasMore ? window[..query.PageSize] : window, hasMore));
    }

    private static bool Matches(AuditEntry e, AuditQuery q) =>
        (q.From is null || e.Timestamp >= q.From)
        && (q.To is null || e.Timestamp < q.To)
        && (q.SubjectId is null || string.Equals(e.SubjectId, q.SubjectId, StringComparison.Ordinal))
        && (q.TargetType is null || e.TargetType == q.TargetType);
}
