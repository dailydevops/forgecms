namespace NetEvolve.ForgeCMS.Abstractions.Assets;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Reads and writes assets such as images and other files.
/// A store may restrict where assets can be written and deleted (writable locations) and which media types it
/// accepts. A save or delete outside a writable location throws <see cref="InvalidAssetPathException"/>; a refused
/// media type on save throws <see cref="ArgumentException"/>. Within a writable location the usual rules apply,
/// for example a missing asset throws <see cref="AssetNotFoundException"/> where documented.
/// </summary>
public interface IAssetStore
{
    /// <summary>Gets an asset.</summary>
    /// <param name="path">The asset path.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The handle, or <see langword="null"/> when the asset does not exist.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is uninitialized (<see langword="default"/>).</exception>
    ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct);

    /// <summary>
    /// Lists assets, ordered by path (ordinal, ascending), so paging is stable between calls.
    /// A page beyond the last page returns empty items with the real <see cref="PagedResult{T}.TotalCount"/>
    /// and the requested <see cref="PagedResult{T}.Page"/> and <see cref="PagedResult{T}.PageSize"/>.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One page of asset metadata.</returns>
    ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct);

    /// <summary>
    /// Saves an asset. The content is read from the current position of <paramref name="content"/> to its end;
    /// the stream is neither rewound nor disposed, the caller owns it. Overwriting an existing asset keeps its
    /// <see cref="AssetId"/>; only the version changes.
    /// </summary>
    /// <param name="path">The asset path.</param>
    /// <param name="content">The content to store.</param>
    /// <param name="contentType">The media type.</param>
    /// <param name="expectedVersion">
    /// The version the caller last read, or <see langword="null"/> for a new asset. A <see langword="null"/> value
    /// on a path that already exists is a conflict.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The metadata of the saved asset with its new version.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is uninitialized (<see langword="default"/>), or <paramref name="contentType"/> is
    /// <see langword="null"/>, empty or whitespace, or the store refuses <paramref name="contentType"/>.
    /// </exception>
    /// <exception cref="InvalidAssetPathException"><paramref name="path"/> is outside a writable location of the store.</exception>
    /// <exception cref="AssetConflictException">
    /// The stored version differs from <paramref name="expectedVersion"/>, or <paramref name="expectedVersion"/> is
    /// <see langword="null"/> and the asset already exists.
    /// </exception>
    /// <exception cref="AssetNotFoundException">The asset to update does not exist.</exception>
    ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    );

    /// <summary>Deletes an asset.</summary>
    /// <param name="path">The asset path.</param>
    /// <param name="expectedVersion">The version the caller last read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ArgumentException"><paramref name="path"/> is uninitialized (<see langword="default"/>).</exception>
    /// <exception cref="InvalidAssetPathException"><paramref name="path"/> is outside a writable location of the store.</exception>
    /// <exception cref="AssetConflictException">The stored version differs from <paramref name="expectedVersion"/>.</exception>
    /// <exception cref="AssetNotFoundException">The asset does not exist inside a writable location.</exception>
    ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct);
}
