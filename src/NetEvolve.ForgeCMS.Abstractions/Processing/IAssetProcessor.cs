namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>
/// Crops, resizes and converts raster images (JPEG, PNG, WebP, AVIF). The contract names no image library. Every call checks the
/// <see cref="AssetProcessingLimits"/> before it decodes pixels and reports an expected rejection as a failed
/// <see cref="ImageProcessingResult"/>. Animation is not kept: the first frame is processed. Implementations are thread safe.
/// </summary>
public interface IAssetProcessor
{
    /// <summary>Cuts the area of <paramref name="request"/> out of the image.</summary>
    /// <param name="input">The image. It is read once, to its end or to the byte limit; it is not disposed.</param>
    /// <param name="request">The area and the output.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The cropped image, or the reason it was refused.</returns>
    ValueTask<ImageProcessingResult> CropAsync(
        Stream input,
        CropRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Scales the image down to the box of <paramref name="request"/>.</summary>
    /// <param name="input">The image. It is read once, to its end or to the byte limit; it is not disposed.</param>
    /// <param name="request">The box and the output.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The resized image, or the reason it was refused.</returns>
    ValueTask<ImageProcessingResult> ResizeAsync(
        Stream input,
        ResizeRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Re-encodes the image in the format of <paramref name="request"/>.</summary>
    /// <param name="input">The image. It is read once, to its end or to the byte limit; it is not disposed.</param>
    /// <param name="request">The output.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The converted image, or the reason it was refused.</returns>
    ValueTask<ImageProcessingResult> ConvertAsync(
        Stream input,
        ConvertRequest request,
        CancellationToken cancellationToken = default
    );
}
