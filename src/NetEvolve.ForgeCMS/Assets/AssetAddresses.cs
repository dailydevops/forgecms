namespace NetEvolve.ForgeCMS.Assets;

using System.Diagnostics.CodeAnalysis;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Maps request paths below <c>/media</c> to asset paths.</summary>
internal static class AssetAddresses
{
    private const string Prefix = "/media";

    /// <summary>Checks whether a path is <c>/media</c> or lies below it (case-sensitive).</summary>
    internal static bool IsMedia(string path) =>
        path.StartsWith(Prefix, StringComparison.Ordinal)
        && (path.Length == Prefix.Length || path[Prefix.Length] == '/');

    /// <summary>
    /// Converts <c>/media/a/b.png</c> to the asset path <c>media/a/b.png</c>. Rejects what the page routes reject
    /// (length, control characters, backslash, leading <c>//</c>) as well as encoded separators and dots, empty and dot
    /// segments, and a trailing slash.
    /// </summary>
    internal static bool TryParse(string path, [NotNullWhen(true)] out AssetPath assetPath)
    {
        assetPath = default;
        if (
            !RequestPaths.IsAcceptable(path)
            || !IsMedia(path)
            || path.Length == Prefix.Length
            || path.Contains("%2e", StringComparison.OrdinalIgnoreCase)
            || path.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || path.Contains("%5c", StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        return AssetPath.TryCreate(path[1..], out assetPath);
    }
}
