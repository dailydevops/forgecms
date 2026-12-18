namespace NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>
/// Records who changed what and when. The contract has no member to change or delete an entry: a store is append only.
/// A store keeps no file, line or storage concept in the contract; the entries are the whole interface.
/// </summary>
public interface IAuditStore
{
    /// <summary>Appends an entry. The entry becomes the newest one.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the entry is stored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// Reads one page of the entries that match the query, newest first: the reverse of the order they were appended in.
    /// </summary>
    /// <param name="query">The query; its page size bounds the result.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page; empty when nothing matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
    ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken);
}
