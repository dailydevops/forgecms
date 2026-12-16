namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Reads and writes content items.</summary>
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
    /// <returns>One page of items.</returns>
    ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct);

    /// <summary>Saves an item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="expectedVersion">The version the caller last read, or <see langword="null"/> for a new item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The saved item with its new version.</returns>
    /// <exception cref="ContentConflictException">The stored version differs from <paramref name="expectedVersion"/>.</exception>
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
