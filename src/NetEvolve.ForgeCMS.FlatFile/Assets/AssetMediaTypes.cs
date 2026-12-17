namespace NetEvolve.ForgeCMS.FlatFile.Assets;

/// <summary>
/// The one table of media types an asset may be saved with. Only these types are accepted on save, and only these
/// are ever returned. Executable or scriptable types (HTML, XHTML, JavaScript, CSS, SVG) and
/// <c>application/octet-stream</c> are not on the list.
/// </summary>
internal static class AssetMediaTypes
{
    /// <summary>The type of a file whose extension is unknown.</summary>
    public const string Fallback = "application/octet-stream";

    // Extension (lowercase, with dot) to media type. The values are the allow-list.
    private static readonly Dictionary<string, string> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".bmp"] = "image/bmp",
        [".ico"] = "image/x-icon",
        [".pdf"] = "application/pdf",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
        [".json"] = "application/json",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".ttf"] = "font/ttf",
        [".otf"] = "font/otf",
        [".mp3"] = "audio/mpeg",
        [".ogg"] = "audio/ogg",
        [".wav"] = "audio/wav",
        [".m4a"] = "audio/mp4",
        [".mp4"] = "video/mp4",
        [".webm"] = "video/webm",
        [".ogv"] = "video/ogg",
        [".zip"] = "application/zip",
    };

    private static readonly Dictionary<string, string> Allowed = ByExtension
        .Values.Distinct()
        .ToDictionary(v => v, v => v, StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the allowed media types.</summary>
    public static IReadOnlyCollection<string> All => Allowed.Values;

    /// <summary>
    /// Checks a supplied media type ignoring case and ignoring parameters such as <c>; charset=utf-8</c>.
    /// </summary>
    /// <param name="mediaType">The supplied type.</param>
    /// <param name="canonical">The lowercase list entry without parameters; this is what the store keeps.</param>
    /// <returns><see langword="true"/> when the type is on the allow-list.</returns>
    public static bool TryGetAllowed(string mediaType, out string canonical)
    {
        var semicolon = mediaType.IndexOf(';', StringComparison.Ordinal);
        return Allowed.TryGetValue((semicolon < 0 ? mediaType : mediaType[..semicolon]).Trim(), out canonical!);
    }

    /// <summary>Gets the type for a file name by its extension (ignoring case), or <see cref="Fallback"/>.</summary>
    public static string FromExtension(string path) => ByExtension.GetValueOrDefault(Path.GetExtension(path), Fallback);
}
