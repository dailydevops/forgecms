namespace NetEvolve.ForgeCMS.Admin.Crop;

using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Variants;

/// <summary>
/// The arithmetic of the crop editor: the largest crop of an aspect ratio, moving and resizing inside the image, and the
/// validation of a crop. Pure and integer based; a crop keeps the ratio of the placement (height follows width, rounded to a pixel).
/// </summary>
internal static class CropMath
{
    /// <summary>The smallest width of a crop in pixels (less when the whole image is smaller).</summary>
    internal const int MinWidth = 16;

    /// <summary>The key for a crop that is too small.</summary>
    internal const string TooSmall = "CropTooSmall";

    /// <summary>The key for a crop that leaves the image.</summary>
    internal const string OutOfBounds = "CropOutOfBounds";

    /// <summary>The key for a crop with another aspect ratio than the placement.</summary>
    internal const string WrongRatio = "CropRatio";

    internal static int HeightFor(int width, AspectRatio ratio) =>
        Math.Max(1, (int)Math.Round((double)width * ratio.Height / ratio.Width, MidpointRounding.AwayFromZero));

    internal static int WidthFor(int height, AspectRatio ratio) =>
        Math.Max(1, (int)Math.Round((double)height * ratio.Width / ratio.Height, MidpointRounding.AwayFromZero));

    /// <summary>The distance in pixels one arrow key press moves or resizes: one percent of the image width, at least one pixel.</summary>
    internal static int Step(int imageWidth) => Math.Max(1, imageWidth / 100);

    /// <summary>The largest width whose crop of the ratio fits into the image.</summary>
    internal static int MaxWidth(int imageWidth, int imageHeight, AspectRatio ratio)
    {
        var width = Math.Max(1, (int)Math.Min(imageWidth, (long)imageHeight * ratio.Width / ratio.Height));
        while (width > 1 && HeightFor(width, ratio) > imageHeight)
        {
            width--;
        }

        return width;
    }

    /// <summary>The smallest width a crop may have in this image.</summary>
    internal static int SmallestWidth(int imageWidth, int imageHeight, AspectRatio ratio) =>
        Math.Min(MinWidth, MaxWidth(imageWidth, imageHeight, ratio));

    /// <summary>
    /// The crop the editor starts with: the saved crop when it is valid for the placement, otherwise the section variant generation
    /// cuts from it (from the whole image without a saved crop). Saving it unchanged leaves the variants as they are.
    /// </summary>
    internal static CropRect Start(int imageWidth, int imageHeight, AspectRatio ratio, CropRect? saved)
    {
        if (saved is not null && Validate(saved, imageWidth, imageHeight, ratio) is null)
        {
            return saved;
        }

        var section = CropSection.Of(imageWidth, imageHeight, ratio, saved);

        // Generation cuts the section of what is saved, and rounding can make the section of a section one pixel smaller. The
        // dimension that was rounded down gets that pixel back (it fits: it was rounded down from a value inside the region).
        var again = CropSection.Of(imageWidth, imageHeight, ratio, section);
        return again.Width != section.Width ? section with { Height = section.Height + 1 }
            : again.Height != section.Height ? section with { Width = section.Width + 1 }
            : section;
    }

    /// <summary>
    /// Gives the crop another width (kept between the smallest and the largest), the height that belongs to it, and keeps its center
    /// where the image allows.
    /// </summary>
    internal static CropRect WithWidth(CropRect crop, int width, int imageWidth, int imageHeight, AspectRatio ratio)
    {
        var w = Math.Clamp(
            width,
            SmallestWidth(imageWidth, imageHeight, ratio),
            MaxWidth(imageWidth, imageHeight, ratio)
        );
        var h = HeightFor(w, ratio);
        return Place(crop.X + ((crop.Width - w) / 2), crop.Y + ((crop.Height - h) / 2), w, h, imageWidth, imageHeight);
    }

    /// <summary>Moves the crop and stops at the edges of the image.</summary>
    internal static CropRect Move(CropRect crop, int dx, int dy, int imageWidth, int imageHeight) =>
        Place(crop.X + dx, crop.Y + dy, crop.Width, crop.Height, imageWidth, imageHeight);

    /// <summary>
    /// Makes any crop valid for the placement and the image: the width is clamped, the height follows the ratio and the crop is moved
    /// inside the image.
    /// </summary>
    internal static CropRect Normalize(CropRect crop, int imageWidth, int imageHeight, AspectRatio ratio) =>
        WithWidth(crop, crop.Width, imageWidth, imageHeight, ratio);

    /// <summary>Checks a crop for the placement and the image.</summary>
    /// <returns>The key of the error, or <see langword="null"/> when the crop is valid.</returns>
    internal static string? Validate(CropRect crop, int imageWidth, int imageHeight, AspectRatio ratio)
    {
        if (
            crop.X < 0
            || crop.Y < 0
            || crop.Width <= 0
            || crop.Height <= 0
            || (long)crop.X + crop.Width > imageWidth
            || (long)crop.Y + crop.Height > imageHeight
        )
        {
            return OutOfBounds;
        }

        if (crop.Width < SmallestWidth(imageWidth, imageHeight, ratio))
        {
            return TooSmall;
        }

        // A pixel grid cannot hold every ratio exactly; one pixel of rounding in either dimension is fine.
        return
            Math.Abs(crop.Height - HeightFor(crop.Width, ratio)) > 1
            && Math.Abs(crop.Width - WidthFor(crop.Height, ratio)) > 1
            ? WrongRatio
            : null;
    }

    private static CropRect Place(int x, int y, int width, int height, int imageWidth, int imageHeight) =>
        new(
            Math.Clamp(x, 0, Math.Max(0, imageWidth - width)),
            Math.Clamp(y, 0, Math.Max(0, imageHeight - height)),
            width,
            height
        );
}
