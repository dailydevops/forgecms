namespace NetEvolve.ForgeCMS.Abstractions.Variants;

using NetEvolve.ForgeCMS.Abstractions.Placements;

/// <summary>The area variants are cut from; shared by variant generation and the crop editor so both agree.</summary>
internal static class CropSection
{
    /// <summary>
    /// Finds the area with the aspect ratio inside the region (the whole image when <paramref name="region"/> is
    /// <see langword="null"/> or does not fit into it), centered in the region.
    /// </summary>
    internal static CropRect Of(int imageWidth, int imageHeight, AspectRatio ratio, CropRect? region)
    {
        var (rx, ry, rw, rh) =
            region is { Width: > 0, Height: > 0, X: >= 0, Y: >= 0 }
            && (long)region.X + region.Width <= imageWidth
            && (long)region.Y + region.Height <= imageHeight
                ? (region.X, region.Y, region.Width, region.Height)
                : (0, 0, imageWidth, imageHeight);

        // Compare by cross-multiplication to stay exact: rw / rh versus ratio.Width / ratio.Height.
        if ((long)rw * ratio.Height > (long)rh * ratio.Width)
        {
            var w = Math.Max(1, (int)Math.Round((double)rh * ratio.Width / ratio.Height));
            return new CropRect(rx + ((rw - w) / 2), ry, w, rh);
        }

        var h = Math.Max(1, (int)Math.Round((double)rw * ratio.Height / ratio.Width));
        return new CropRect(rx, ry + ((rh - h) / 2), rw, h);
    }
}
