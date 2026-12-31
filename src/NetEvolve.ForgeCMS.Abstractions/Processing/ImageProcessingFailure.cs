namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Why an image was not processed. The value is a fixed key for localized messages.</summary>
public enum ImageProcessingFailure
{
    /// <summary>The input is larger than <see cref="AssetProcessingLimits.MaxInputBytes"/>. Nothing was decoded.</summary>
    InputTooLarge,

    /// <summary>The input is wider or higher than the limits allow. Only the header was read.</summary>
    DimensionsTooLarge,

    /// <summary>The input is empty or not JPEG, PNG, WebP or AVIF (the type is detected from the content, never from a name).</summary>
    UnsupportedFormat,

    /// <summary>The input has a supported signature but cannot be decoded.</summary>
    CorruptInput,

    /// <summary>The request is invalid: a size is not positive, the crop area is outside the image, the resize box is empty or the quality is out of range.</summary>
    InvalidRequest,
}
