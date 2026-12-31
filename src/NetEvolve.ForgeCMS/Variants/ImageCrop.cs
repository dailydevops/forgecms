namespace NetEvolve.ForgeCMS.Variants;

/// <summary>
/// The area of an original image, in pixels of the upright image (EXIF orientation applied), that the variants are cut from.
/// Placements with a different aspect ratio take a centered section of the area.
/// </summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public sealed record ImageCrop(int X, int Y, int Width, int Height);
