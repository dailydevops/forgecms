namespace NetEvolve.ForgeCMS.Variants;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>
/// The storage scheme of derived assets. The variants of <c>dir/name.jpg</c> live in the folder
/// <c>dir/_variants/name.jpg/</c> and are called <c>&lt;placement&gt;-&lt;width&gt;.&lt;ext&gt;</c>. The folder is a sibling of the original (a
/// file and a folder cannot share a path), is derived from the original path only, and holds nothing else except
/// <c>crop.json</c>. Placement names contain no dot and the width is the part after the last hyphen, so two variants never
/// share a path. Deleting the original deletes the folder.
/// </summary>
internal static class VariantNaming
{
    internal const string FolderName = "_variants";
    internal const string CropFileName = "crop.json";

    /// <summary>The asset that records the placement hash of the last complete generation.</summary>
    internal static AssetPath Marker { get; } = new($"media/{FolderName}/placements.json");

    internal static string FolderOf(AssetPath original)
    {
        var value = original.Value;
        var slash = value.LastIndexOf('/', StringComparison.Ordinal);
        return slash < 0
            ? $"{FolderName}/{value}/"
            : string.Create(CultureInfo.InvariantCulture, $"{value[..slash]}/{FolderName}/{value[(slash + 1)..]}/");
    }

    internal static AssetPath For(AssetPath original, string placement, int width, ImageFormat format) =>
        new(string.Create(CultureInfo.InvariantCulture, $"{FolderOf(original)}{placement}-{width}{Extension(format)}"));

    internal static AssetPath CropOf(AssetPath original) => new(FolderOf(original) + CropFileName);

    /// <summary>Gets a value indicating whether the path lies in a variant folder; such assets are never processed.</summary>
    internal static bool IsVariantPath(AssetPath path) => path.Value.Split('/').Contains(FolderName);

    internal static string Extension(ImageFormat format) =>
        format switch
        {
            ImageFormat.Jpeg => ".jpg",
            ImageFormat.Png => ".png",
            ImageFormat.WebP => ".webp",
            _ => ".avif",
        };
}
