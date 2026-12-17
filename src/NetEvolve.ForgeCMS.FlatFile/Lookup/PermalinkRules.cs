namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using System.Globalization;
using System.Text;
using System.Text.Unicode;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// Validates the <c>permalink</c> front matter value. A permalink is untrusted input and becomes a redirect
/// target, so only a plain site-relative path passes; see <c>IContentRouteIndex</c> for the rules.
/// </summary>
internal static class PermalinkRules
{
    /// <summary>The longest accepted permalink, the same limit as for request paths.</summary>
    internal const int MaxLength = 2048;

    /// <summary>Checks a permalink value.</summary>
    /// <param name="value">The front matter value.</param>
    /// <param name="reserved">The reserved prefixes (fixed and host); <see langword="null"/> means only the fixed ones.</param>
    /// <returns>The reason why the value is invalid, or <see langword="null"/> when it is valid.</returns>
    internal static string? Check(object? value, ReservedPrefixSet? reserved = null)
    {
        if (value is not string s)
        {
            return "the value is not a string";
        }

        if (s.Length > MaxLength)
        {
            return $"it is longer than {MaxLength} characters";
        }

        if (s.Length == 0 || s[0] != '/')
        {
            return "it does not start with '/'";
        }

        if (s == "/")
        {
            return null;
        }

        if (!Utf16.IsValid(s))
        {
            return "it is not valid Unicode";
        }

        foreach (var rune in s.EnumerateRunes())
        {
            if (
                rune.Value is '\\' or '?' or '#'
                || Rune.GetUnicodeCategory(rune)
                    is UnicodeCategory.Control
                        or UnicodeCategory.Format
                        or UnicodeCategory.LineSeparator
                        or UnicodeCategory.ParagraphSeparator
                        or UnicodeCategory.SpaceSeparator
            )
            {
                return "it contains a backslash, '?', '#', a control, format or white-space character";
            }
        }

        if (HasPercentEscape(s))
        {
            return "it contains a percent-encoded sequence";
        }

        // One trailing slash is accepted and means the same as none; "//" and "/a//" keep an empty segment.
        var segments = Normalize(s)[1..].Split('/');
        if (segments.Any(segment => segment.Length == 0))
        {
            return "it has an empty segment or more than one trailing slash";
        }

        if (segments.Any(segment => segment is "." or ".."))
        {
            return "it has a dot segment";
        }

        return (reserved ?? ReservedPrefixSet.Default).IsReserved(Normalize(s))
            ? "it lies below a reserved prefix"
            : null;
    }

    /// <summary>The permalink without its one optional trailing slash; <c>/</c> stays. Call only for a value that passed <see cref="Check"/>.</summary>
    /// <param name="permalink">A valid permalink.</param>
    /// <returns>The normalized permalink.</returns>
    internal static string Normalize(string permalink) =>
        permalink.Length > 1 && permalink[^1] == '/' ? permalink[..^1] : permalink;

    /// <summary>The address a page-local file gets when its page has the given permalink: <c>&lt;permalink&gt;/&lt;file&gt;</c>.</summary>
    /// <param name="permalink">The normalized valid permalink of the page.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The address; it is not necessarily valid, check it with <see cref="Check"/>.</returns>
    internal static string MovedAddress(string permalink, string fileName) =>
        (permalink == "/" ? string.Empty : permalink) + "/" + fileName;

    /// <summary>Formats a value for a log message: control characters are escaped, long values are cut.</summary>
    /// <param name="value">The front matter value.</param>
    /// <returns>A single-line, quoted representation.</returns>
    internal static string Show(object? value)
    {
        var text = value switch
        {
            null => "null",
            string s => s,
            _ => value.GetType().Name,
        };
        var builder = new StringBuilder("'");
        foreach (var c in text.Length > 100 ? text[..100] : text)
        {
            _ =
                char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format
                    ? builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}")
                    : builder.Append(c);
        }

        return builder.Append(text.Length > 100 ? "...'" : "'").ToString();
    }

    private static bool HasPercentEscape(string s)
    {
        for (var i = 0; i + 2 < s.Length; i++)
        {
            if (s[i] == '%' && char.IsAsciiHexDigit(s[i + 1]) && char.IsAsciiHexDigit(s[i + 2]))
            {
                return true;
            }
        }

        return false;
    }
}
