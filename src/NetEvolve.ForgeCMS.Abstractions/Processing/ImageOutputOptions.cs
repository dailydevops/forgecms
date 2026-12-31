namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>How the result is encoded. Metadata (EXIF, ICC, XMP) is always removed; the EXIF orientation is applied to the pixels first.</summary>
public sealed record ImageOutputOptions
{
    /// <summary>Gets the target format; <see langword="null"/> keeps the format of the source.</summary>
    public ImageFormat? Format { get; init; }

    /// <summary>
    /// Gets the quality from 1 to 100 for the lossy formats; <see langword="null"/> uses the implementation default. PNG is lossless
    /// and ignores it.
    /// </summary>
    public int? Quality { get; init; }
}
