namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>
/// The outcome of an <see cref="IAssetProcessor"/> call. An expected rejection (too large, unsupported, invalid request) is a failed
/// result, not an exception.
/// </summary>
public sealed record ImageProcessingResult
{
    private ImageProcessingResult() { }

    /// <summary>Gets a value indicating whether the image was processed.</summary>
    public bool IsSuccess => Failure is null;

    /// <summary>Gets why nothing was produced; <see langword="null"/> on success.</summary>
    public ImageProcessingFailure? Failure { get; private init; }

    /// <summary>Gets the encoded image; empty on failure.</summary>
    public ReadOnlyMemory<byte> Content { get; private init; }

    /// <summary>Gets the format of <see cref="Content"/>; <see langword="null"/> on failure.</summary>
    public ImageFormat? Format { get; private init; }

    /// <summary>Gets the media type of <see cref="Content"/>, for example <c>image/webp</c>; <see langword="null"/> on failure.</summary>
    public string? ContentType =>
        Format switch
        {
            ImageFormat.Jpeg => "image/jpeg",
            ImageFormat.Png => "image/png",
            ImageFormat.WebP => "image/webp",
            ImageFormat.Avif => "image/avif",
            _ => null,
        };

    /// <summary>Gets the width of the result in pixels; zero on failure.</summary>
    public int Width { get; private init; }

    /// <summary>Gets the height of the result in pixels; zero on failure.</summary>
    public int Height { get; private init; }

    /// <summary>Creates a successful result.</summary>
    /// <param name="content">The encoded image.</param>
    /// <param name="format">The format of <paramref name="content"/>.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The result.</returns>
    public static ImageProcessingResult Success(
        ReadOnlyMemory<byte> content,
        ImageFormat format,
        int width,
        int height
    ) =>
        new()
        {
            Content = content,
            Format = format,
            Width = width,
            Height = height,
        };

    /// <summary>Creates a failed result.</summary>
    /// <param name="failure">The reason.</param>
    /// <returns>The result.</returns>
    public static ImageProcessingResult Fail(ImageProcessingFailure failure) => new() { Failure = failure };
}
