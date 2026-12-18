namespace NetEvolve.ForgeCMS.Admin.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Outcome of an asset action: the stored path, or the key of a localized message. Never carries exception text.</summary>
internal sealed record AssetActionResult(AssetPath? Path, string? ErrorKey)
{
    internal bool IsSuccess => ErrorKey is null;

    internal static AssetActionResult Ok(AssetPath path) => new(path, null);

    internal static AssetActionResult Fail(string key) => new(null, key);
}
