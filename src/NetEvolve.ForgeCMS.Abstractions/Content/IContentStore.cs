namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Reads and writes content items.</summary>
/// <remarks>
/// Every implementation must follow these rules:
/// <list type="bullet">
/// <item><description>Sort ties: items with an equal sort value are ordered by <see cref="ContentItem.Path"/>, ordinal ascending, in both sort directions.</description></item>
/// <item><description>Missing sort value: items whose sort field (<c>Order</c> or <c>Date</c>) is <see langword="null"/> come last in ascending and descending order, ordered among themselves by path, ordinal ascending.</description></item>
/// <item><description>Title sort: titles are compared ordinally, ignoring case (<see cref="StringComparison.OrdinalIgnoreCase"/>).</description></item>
/// <item><description>Body in query results: <see cref="QueryAsync"/> may return items with an empty <see cref="ContentItem.Body"/>, or with the complete body; never with a partial or different one. An empty body in a query result therefore does not mean that the item has no body. A caller that reads the body, or that saves, copies, hashes or compares the whole item, must read it with <see cref="GetAsync"/> first; <see cref="GetAsync"/> always returns the complete body.</description></item>
/// <item><description>Page beyond the end: <see cref="QueryAsync"/> returns empty <c>Items</c> with the real <c>TotalCount</c> and the requested <c>Page</c> and <c>PageSize</c>.</description></item>
/// <item><description>Save without expected version: <see cref="SaveAsync"/> with a <see langword="null"/> <c>expectedVersion</c> on an existing path throws <see cref="ContentConflictException"/>.</description></item>
/// <item><description><see cref="ContentItem.Version"/> on save: <c>item.Version</c> and <c>expectedVersion</c> must be equal (both <see langword="null"/> for a new item); otherwise <see cref="SaveAsync"/> throws <see cref="ArgumentException"/>. This check comes before the existence and conflict checks.</description></item>
/// <item><description>Collection and path: the contract does not constrain the relation between <see cref="ContentItem.Collection"/> and the first path segment; a store does not check it.</description></item>
/// </list>
/// </remarks>
public interface IContentStore
{
    /// <summary>Gets an item.</summary>
    /// <param name="path">The item path.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The item, or <see langword="null"/> when it does not exist.</returns>
    ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct);

    /// <summary>Queries items.</summary>
    /// <param name="query">The query.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One page of items. Their <see cref="ContentItem.Body"/> may be empty; read the item with <see cref="GetAsync"/> to get it.</returns>
    ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct);

    /// <summary>Saves an item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="expectedVersion">The version the caller last read, or <see langword="null"/> for a new item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved item with its new version.</returns>
    /// <remarks>
    /// A store may enforce the relation between path and collection, for example when it derives the collection
    /// from its configuration. Such a store throws <see cref="ArgumentException"/> when <c>item.Collection</c>
    /// differs from the collection it derives for the path, and when the path lies outside every collection it
    /// knows. A store that does not enforce the relation accepts any <c>item.Collection</c> and returns it unchanged.
    /// </remarks>
    /// <exception cref="ArgumentException"><c>item.Version</c> differs from <paramref name="expectedVersion"/>, or an enforcing store rejects the collection or path, such as a path whose language folder and file suffix name different languages.</exception>
    /// <exception cref="ContentConflictException">The stored version differs from <paramref name="expectedVersion"/>, the path exists and <paramref name="expectedVersion"/> is <see langword="null"/>, or a store with several languages finds another file of the same page and language.</exception>
    /// <exception cref="ContentNotFoundException">The item to update does not exist.</exception>
    ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct);

    /// <summary>Deletes an item.</summary>
    /// <param name="path">The item path.</param>
    /// <param name="expectedVersion">The version the caller last read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ContentConflictException">The stored version differs from <paramref name="expectedVersion"/>.</exception>
    /// <exception cref="ContentNotFoundException">The item does not exist.</exception>
    ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct);
}
