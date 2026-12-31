namespace NetEvolve.ForgeCMS.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Stores the crop of an original asset and regenerates its variants.</summary>
public interface IVariantCropService
{
    /// <summary>
    /// Stores the crop next to the variants of the original and queues their regeneration; the call does not wait for the
    /// regeneration.
    /// </summary>
    /// <param name="original">The path of the original asset.</param>
    /// <param name="crop">The crop; its edges must be inside the image, which is checked when the variants are generated.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the crop is stored.</returns>
    /// <exception cref="ArgumentException">The path is a variant path or the crop has no positive size.</exception>
    ValueTask SaveCropAsync(AssetPath original, ImageCrop crop, CancellationToken cancellationToken = default);
}
