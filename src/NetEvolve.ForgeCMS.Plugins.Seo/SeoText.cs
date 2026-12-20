namespace NetEvolve.ForgeCMS.Plugins.Seo;

using System.Globalization;

/// <summary>Text rules of the plugin.</summary>
internal static class SeoText
{
    internal const string Ellipsis = "\u2026";

    /// <summary>
    /// Shortens a text to at most <paramref name="max"/> characters including a trailing ellipsis, at a word boundary; a text without a
    /// space is cut at a text element boundary. A text that fits is returned unchanged.
    /// </summary>
    internal static string Shorten(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var limit = max - 1;
        var cut = text[limit] == ' ' ? limit : LastSpace(text, limit);
        if (cut <= 0)
        {
            cut = limit;
            while (cut > 0 && (char.IsLowSurrogate(text[cut]) || IsExtending(text[cut])))
            {
                cut--;
            }
        }

        return text[..cut].TrimEnd(' ', ',', ';', ':', '-') + Ellipsis;
    }

    private static int LastSpace(string text, int before) => text.AsSpan(0, before).LastIndexOf(' ');

    private static bool IsExtending(char c) =>
        c == '\u200D'
        || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
}
