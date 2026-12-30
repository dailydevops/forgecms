namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Reads the revision history of content items. Optional: a store that keeps no history registers no implementation.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>Availability: the absence of this service in dependency injection means "revisions are not available" (the FlatFile store registers none); callers hide the revision UI then.</description></item>
/// <item><description>Capture: the store that implements this interface records one revision per successful <see cref="IContentStore.SaveAsync"/>, including the first, in the same transaction as the save. A failed save (for example a conflict) records none. The newest revision equals the current item. <see cref="ContentRevision.AuthorId"/> is taken from <see cref="ContentItem.LastModifiedById"/>.</description></item>
/// <item><description>Delete: <see cref="IContentStore.DeleteAsync"/> removes the revisions of the item with it; deleted items cannot be restored.</description></item>
/// <item><description>Retention: how many revisions are kept is the business of the store; a store may prune the oldest first. The current state counts as one revision.</description></item>
/// <item><description>Restore: there is no restore method. Restoring is a normal save of an older snapshot through the regular save command, so authorization, review rules and change notifications apply.</description></item>
/// <item><description>Authorization: listing and reading need the same right as editing the item. The store does not check it; callers enforce it.</description></item>
/// <item><description>Order: newest first by <see cref="ContentRevisionSummary.CreatedAt"/>, then by insertion order (later inserted first).</description></item>
/// </list>
/// </remarks>
public interface IContentRevisionStore
{
    /// <summary>Lists the revisions of an item, newest first, without the item snapshots.</summary>
    /// <param name="path">The item path.</param>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The page size; greater than 0.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One page of summaries; empty with <c>TotalCount</c> 0 when the item has no revisions.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> or <paramref name="pageSize"/> is less than 1.</exception>
    ValueTask<PagedResult<ContentRevisionSummary>> ListAsync(
        ContentPath path,
        int page,
        int pageSize,
        CancellationToken ct
    );

    /// <summary>Gets one revision with its full item snapshot.</summary>
    /// <param name="path">The item path.</param>
    /// <param name="revisionId">The revision identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The revision, or <see langword="null"/> when it does not exist for that path (never saved, pruned or deleted).</returns>
    ValueTask<ContentRevision?> GetAsync(ContentPath path, string revisionId, CancellationToken ct);
}
