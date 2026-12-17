namespace NetEvolve.ForgeCMS.FlatFile.Assets;

/// <summary>Names that are never addressable as assets, so an asset write can never touch content or configuration.</summary>
internal static class AssetNames
{
    /// <summary>The suffix of a companion file that holds the media type of an asset.</summary>
    public const string CompanionSuffix = ".meta.json";

    private static readonly string[] Forbidden = [".md", ".markdown", ".yaml", ".yml", CompanionSuffix];

    /// <summary>
    /// Gets a value indicating whether a relative path is not addressable: a segment starts with a dot, or the file
    /// is Markdown, YAML (<c>forgecms.yaml</c> included) or a companion file. Compared ignoring case.
    /// </summary>
    public static bool IsForbidden(string path) =>
        path.Split('/').Any(s => s.StartsWith('.', StringComparison.Ordinal))
        || Forbidden.Any(f => path.EndsWith(f, StringComparison.OrdinalIgnoreCase));
}
