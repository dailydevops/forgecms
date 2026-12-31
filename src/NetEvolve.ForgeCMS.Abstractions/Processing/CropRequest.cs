namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Cuts a rectangle out of the image, measured in pixels from the top left corner after the EXIF orientation is applied.</summary>
/// <param name="X">The left edge of the area, zero or more.</param>
/// <param name="Y">The top edge of the area, zero or more.</param>
/// <param name="Width">The width of the area, at least 1.</param>
/// <param name="Height">The height of the area, at least 1.</param>
public sealed record CropRequest(int X, int Y, int Width, int Height)
{
    /// <summary>Gets how the result is encoded.</summary>
    public ImageOutputOptions Output { get; init; } = new();
}
