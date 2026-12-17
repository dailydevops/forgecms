namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

using System.Globalization;

/// <summary>
/// Makes text that comes from content (paths, link targets, front matter values) safe to store and to log: it is
/// plain data, limited in length and free of control characters.
/// </summary>
public static class ContentDiagnosticText
{
    /// <summary>The maximum length of a stored text.</summary>
    public const int MaxLength = 500;

    /// <summary>
    /// Replaces control, format (including bidirectional controls), line and paragraph separator characters and
    /// unpaired surrogates with <c>?</c> and cuts the value at <see cref="MaxLength"/> characters (ending with <c>...</c>).
    /// </summary>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    /// <returns>The cleaned text; empty for <see langword="null"/>.</returns>
    public static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var cut = value.Length > MaxLength;
        var length = cut ? MaxLength - 3 : value.Length;
        if (cut && char.IsHighSurrogate(value[length - 1]))
        {
            length--;
        }

        var cleaned = string.Create(length, value, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                var pair =
                    (char.IsHighSurrogate(c) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
                    || (char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(source[i - 1]));
                span[i] = (!pair && char.IsSurrogate(c)) || IsUnsafe(c) ? '?' : c;
            }
        });
        return cut ? cleaned + "..." : cleaned;
    }

    private static bool IsUnsafe(char c) =>
        CharUnicodeInfo.GetUnicodeCategory(c)
            is UnicodeCategory.Control
                or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator;
}
