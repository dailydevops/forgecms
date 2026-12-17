namespace NetEvolve.ForgeCMS.Assets;

using Microsoft.Net.Http.Headers;

/// <summary>Decides which stored media types may be shown inline in the site origin.</summary>
internal static class AssetContentTypes
{
    internal const string Fallback = "application/octet-stream";

    private static readonly HashSet<string> InlineTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/json",
        "application/zip",
        "application/font-woff",
        "application/vnd.ms-fontobject",
        "text/plain",
        "text/csv",
    };

    /// <summary>
    /// Returns the media type (without parameters) when it is on the inline allow-list: images except SVG, audio, video,
    /// fonts, PDF, plain text, CSV, JSON and ZIP. Everything else, including unparsable values, gives <see langword="false"/>.
    /// </summary>
    internal static bool TryGetInline(string? stored, out string mediaType)
    {
        mediaType = Fallback;
        if (
            !MediaTypeHeaderValue.TryParse(stored, out var parsed)
            || parsed.MediaType.Value is not { } type
            || type.Contains('*', StringComparison.Ordinal)
            || type.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
            || type.Contains("svg", StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        var allowed =
            InlineTypes.Contains(type)
            || type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
            || type.StartsWith("font/", StringComparison.OrdinalIgnoreCase);
        if (allowed)
        {
            mediaType = type;
        }

        return allowed;
    }
}
