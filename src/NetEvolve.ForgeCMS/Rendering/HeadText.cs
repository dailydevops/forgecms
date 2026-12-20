namespace NetEvolve.ForgeCMS.Rendering;

using System.Globalization;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The rules for the plain text and the addresses of the head model: text is trimmed, free of control characters, whitespace
/// collapsed and cut at a text element boundary; it is never encoded for an output format. An address is accepted only in
/// the few forms below and always becomes an absolute <c>http</c> or <c>https</c> address.
/// </summary>
internal static class HeadText
{
    internal const int MaxTitleLength = 200;
    internal const int MaxDescriptionLength = 300;
    internal const int MaxImageLength = 500;
    internal const int MaxCrumbs = 10;

    /// <summary>
    /// Returns the cleaned text, or <see langword="null"/> when nothing is left. Whitespace (also a line break or a tab) becomes one
    /// space; other control characters, bidirectional overrides and lone surrogates are removed.
    /// </summary>
    internal static string? Clean(string? text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(text.Length, max + 16));
        var space = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                Append(builder, ref space, c, text[++i]);
            }
            else if (!char.IsSurrogate(c) && !char.IsControl(c) && !IsBidiControl(c))
            {
                Append(builder, ref space, c, null);
            }
        }

        return Cut(builder.ToString(), max) is { Length: > 0 } cut ? cut : null;
    }

    // Cuts at a text element boundary, so no surrogate pair or combining sequence is split; the cut end is trimmed again.
    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var end = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext() && elements.ElementIndex + ((string)elements.Current).Length <= max)
        {
            end = elements.ElementIndex + ((string)elements.Current).Length;
        }

        return text[..end].TrimEnd();
    }

    private static void Append(StringBuilder builder, ref bool space, char first, char? second)
    {
        if (space)
        {
            _ = builder.Append(' ');
            space = false;
        }

        _ = builder.Append(first);
        if (second is { } low)
        {
            _ = builder.Append(low);
        }
    }

    private static bool IsBidiControl(char c) => c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>
    /// Reads an image address: a site-relative path (starts with <c>/</c>, not <c>//</c>, no backslash, no query, fragment,
    /// percent sign, whitespace, control character or dot segment) or an absolute <c>http</c>/<c>https</c> address without user
    /// information; at most <see cref="MaxImageLength"/> characters. Anything else is <see langword="null"/>.
    /// </summary>
    internal static Uri? Image(SiteConfiguration site, object? value)
    {
        if (value is not string raw)
        {
            return null;
        }

        var text = raw.Trim();
        if (text.Length is 0 or > MaxImageLength || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return null;
        }

        if (text[0] == '/')
        {
            return
                text.Length > 1
                && text[1] != '/'
                && !text.Any(c => c is '\\' or '?' or '#' or '%')
                && !text.Split('/').Any(s => s is "." or "..")
                ? new Uri(AbsoluteUrls.Resolve(site, text), UriKind.Absolute)
                : null;
        }

        return
            Uri.TryCreate(text, UriKind.Absolute, out var absolute)
            && absolute.Scheme is "http" or "https"
            && absolute.Host.Length > 0
            && absolute.UserInfo.Length == 0
            && !text.Contains('\\', StringComparison.Ordinal)
            ? absolute
            : null;
    }
}
