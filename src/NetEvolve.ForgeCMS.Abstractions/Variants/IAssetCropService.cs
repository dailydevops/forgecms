namespace NetEvolve.ForgeCMS.Abstractions.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Stores the crop an author chose for each placement of an original image and regenerates the variants of that placement.</summary>
public interface IAssetCropService
{
    /// <summary>Gets the crops of the original by placement name (ordinal). Placements without a crop are not listed.</summary>
    /// <param name="assetPath">The path of the original asset.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The crops; empty when there are none.</returns>
    ValueTask<IReadOnlyDictionary<string, CropRect>> GetCropsAsync(
        AssetPath assetPath,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Stores the crop of one placement and queues the regeneration of the variants of that placement only; the call does not wait
    /// for the regeneration. The crops of the other placements stay as they are.
    /// </summary>
    /// <param name="assetPath">The path of the original asset.</param>
    /// <param name="placementName">The name of a known placement.</param>
    /// <param name="crop">The crop; its edges must be inside the image, which is checked when the variants are generated.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the crop is stored.</returns>
    /// <exception cref="ArgumentException">The path is a variant path, the placement is unknown or the crop has no positive size.</exception>
    ValueTask SaveCropAsync(
        AssetPath assetPath,
        string placementName,
        CropRect crop,
        CancellationToken cancellationToken = default
    );
}
