namespace NetEvolve.ForgeCMS.Abstractions.Variants;

/// <summary>An area of an original image, in pixels of the upright image (EXIF orientation applied).</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public sealed record CropRect(int X, int Y, int Width, int Height);
