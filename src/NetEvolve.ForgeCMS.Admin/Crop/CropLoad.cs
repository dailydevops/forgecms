namespace NetEvolve.ForgeCMS.Admin.Crop;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Variants;

/// <summary>An image prepared for the editor: its path, its size in pixels and the saved crops by placement; or the key of the error.</summary>
internal sealed record CropLoad(
    AssetPath? Path,
    int Width,
    int Height,
    IReadOnlyDictionary<string, CropRect> Crops,
    string? ErrorKey
)
{
    internal bool IsSuccess => ErrorKey is null;

    internal static CropLoad Fail(string key) => new(null, 0, 0, new Dictionary<string, CropRect>(), key);
}
