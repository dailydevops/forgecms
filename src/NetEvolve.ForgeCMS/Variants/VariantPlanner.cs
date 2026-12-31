namespace NetEvolve.ForgeCMS.Variants;

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>The pure decisions of variant generation: which variants exist, which area they are cut from, when to regenerate.</summary>
internal static class VariantPlanner
{
    // Bumped when the way variants are produced changes, so every variant is regenerated once.
    private const string SchemeVersion = "v1";

    internal static readonly ImageFormat[] Formats = [ImageFormat.WebP, ImageFormat.Avif];

    /// <summary>Plans every size of every placement in every format.</summary>
    internal static IReadOnlyList<VariantSpec> Plan(AssetPath original, IEnumerable<Placement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        var specs = new List<VariantSpec>();
        foreach (var placement in placements)
        {
            foreach (var width in placement.Sizes)
            {
                foreach (var format in Formats)
                {
                    specs.Add(
                        new VariantSpec(
                            placement,
                            width,
                            format,
                            VariantNaming.For(original, placement.Name, width, format)
                        )
                    );
                }
            }
        }

        return specs;
    }

    /// <summary>
    /// Finds the area with the aspect ratio inside the region (the whole image when <paramref name="region"/> is
    /// <see langword="null"/> or does not fit into it), centered in the region.
    /// </summary>
    internal static (int X, int Y, int Width, int Height) CropRect(
        int imageWidth,
        int imageHeight,
        AspectRatio ratio,
        ImageCrop? region
    )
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
            return (rx + ((rw - w) / 2), ry, w, rh);
        }

        var h = Math.Max(1, (int)Math.Round((double)rw * ratio.Height / ratio.Width));
        return (rx, ry + ((rh - h) / 2), rw, h);
    }

    /// <summary>Hashes the placements (names, ratios, sizes) with the scheme version; equal for equal definitions.</summary>
    internal static string Hash(IEnumerable<Placement> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        var text = new StringBuilder(SchemeVersion);
        foreach (var p in placements.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $";{p.Name}={p.AspectRatio}:{string.Join(',', p.Sizes)}");
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
