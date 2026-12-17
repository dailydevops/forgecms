namespace NetEvolve.ForgeCMS.Abstractions.Assets;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Reads and writes assets such as images and other files.</summary>
public interface IAssetStore
{
    /// <summary>Gets an asset.</summary>
    /// <param name="path">The asset path.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The handle, or <see langword="null"/> when the asset does not exist.</returns>
    ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct);

    /// <summary>Lists assets.</summary>
    /// <param name="query">The query.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One page of asset metadata.</returns>
    ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct);

    /// <summary>Saves an asset.</summary>
    /// <param name="path">The asset path.</param>
    /// <param name="content">The content to store.</param>
    /// <param name="contentType">The media type.</param>
    /// <param name="expectedVersion">The version the caller last read, or <see langword="null"/> for a new asset.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The metadata of the saved asset with its new version.</returns>
    /// <exception cref="AssetConflictException">The stored version differs from <paramref name="expectedVersion"/>.</exception>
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
    /// <exception cref="AssetConflictException">The stored version differs from <paramref name="expectedVersion"/>.</exception>
    /// <exception cref="AssetNotFoundException">The asset does not exist.</exception>
    ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct);
}
