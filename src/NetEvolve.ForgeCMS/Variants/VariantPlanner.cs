namespace NetEvolve.ForgeCMS.Variants;

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;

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
        var section = CropSection.Of(
            imageWidth,
            imageHeight,
            ratio,
            region is null ? null : new CropRect(region.X, region.Y, region.Width, region.Height)
        );
        return (section.X, section.Y, section.Width, section.Height);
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
