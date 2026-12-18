namespace NetEvolve.ForgeCMS.Diagnostics;

/// <summary>One reference found in raw HTML: the element, the attribute, the value and the offset of the tag start.</summary>
internal readonly record struct RawHtmlReference(string Element, string Attribute, string Value, int Offset);

/// <summary>
/// A minimal, tolerant scan of raw HTML for the references the renderer outputs: <c>img[src, srcset]</c>,
/// <c>a[href]</c>, <c>source[src, srcset]</c>, <c>video[src, poster]</c>, <c>audio[src]</c> and <c>link[href]</c>. One
/// forward pass, no regular expression, no recursion, never throws. Known gaps: values written with character
/// references are not decoded, attributes built by script are not seen, and the error recovery of browsers for
/// malformed markup is only approximated (the first of a repeated attribute wins, an unclosed quote runs to the end).
/// </summary>
internal static class RawHtmlScanner
{
    /// <summary>The most characters of one attribute value that are read.</summary>
    internal const int MaxValueLength = 2048;

    // Element, then the attributes that count; "srcset" is split into candidates.
    private static readonly (string Element, string[] Attributes)[] Rules =
    [
        ("img", ["src", "srcset"]),
        ("a", ["href"]),
        ("source", ["src", "srcset"]),
        ("video", ["src", "poster"]),
        ("audio", ["src"]),
        ("link", ["href"]),
    ];

    /// <summary>Scans the text of one HTML block or inline.</summary>
    /// <param name="html">The raw HTML.</param>
    /// <param name="found">Receives the references in document order.</param>
    /// <param name="max">The most references to collect.</param>
    /// <returns><see langword="true"/> when more than <paramref name="max"/> references exist; the scan stopped.</returns>
    internal static bool Scan(ReadOnlySpan<char> html, List<RawHtmlReference> found, int max)
    {
        var i = 0;
        while (i < html.Length)
        {
            var lt = html[i..].IndexOf('<');
            if (lt < 0)
            {
                return false;
            }

            var start = i + lt;
            i = start + 1;
            if (i >= html.Length)
            {
                return false;
            }

            var c = html[i];
            if (c is '!' or '?' or '/')
            {
                i = SkipSpecial(html, i);
                continue;
            }

            if (!char.IsAsciiLetter(c))
            {
                continue;
            }

            var nameEnd = i;
            while (nameEnd < html.Length && !IsNameEnd(html[nameEnd]))
            {
                nameEnd++;
            }

            var name = html[i..nameEnd];
            i = nameEnd;
            var rule = RuleOf(name);
            var seen = 0;
            while (i < html.Length)
            {
                while (i < html.Length && (char.IsWhiteSpace(html[i]) || html[i] == '/'))
                {
                    i++;
                }

                if (i >= html.Length)
                {
                    break;
                }

                if (html[i] == '>')
                {
                    i++;
                    break;
                }

                var attributeStart = i;
                // A name never starts with '=': a stray one is part of the name, which keeps the loop moving.
                i++;
                while (i < html.Length && html[i] is not ('=' or '>' or '/') && !char.IsWhiteSpace(html[i]))
                {
                    i++;
                }

                var attribute = html[attributeStart..i];
                while (i < html.Length && char.IsWhiteSpace(html[i]))
                {
                    i++;
                }

                if (i >= html.Length || html[i] != '=')
                {
                    continue;
                }

                i++;
                while (i < html.Length && char.IsWhiteSpace(html[i]))
                {
                    i++;
                }

                var value = ReadValue(html, ref i, out var cut);
                var index = rule is null ? -1 : IndexOf(rule.Value.Attributes, attribute);
                if (index < 0 || (seen & (1 << index)) != 0)
                {
                    continue;
                }

                seen |= 1 << index;
                var attributeName = rule!.Value.Attributes[index];
                if (
                    Add(found, max, rule.Value.Element, attributeName, value, cut, start)
                )
                {
                    return true;
                }
            }

            // The content of script, style and textarea is text, never markup.
            if (name.Equals("script", StringComparison.OrdinalIgnoreCase)
                || name.Equals("style", StringComparison.OrdinalIgnoreCase)
                || name.Equals("textarea", StringComparison.OrdinalIgnoreCase))
            {
                i = SkipRawText(html, i, name);
            }
        }

        return false;
    }

    private static bool Add(
        List<RawHtmlReference> found,
        int max,
        string element,
        string attribute,
        ReadOnlySpan<char> value,
        bool cut,
        int offset
    )
    {
        if (cut)
        {
            // Too long to be a valid target; one more than the limit keeps it invalid.
            return Push(found, max, new(element, attribute, value.ToString(), offset));
        }

        if (attribute != "srcset")
        {
            return !value.IsWhiteSpace() && Push(found, max, new(element, attribute, value.ToString(), offset));
        }

        // srcset: candidates are separated by commas; each is a URL (no white space) with optional descriptors.
        var i = 0;
        while (i < value.Length)
        {
            while (i < value.Length && (char.IsWhiteSpace(value[i]) || value[i] == ','))
            {
                i++;
            }

            var urlStart = i;
            while (i < value.Length && !char.IsWhiteSpace(value[i]))
            {
                i++;
            }

            var url = value[urlStart..i];
            while (!url.IsEmpty && url[^1] == ',')
            {
                url = url[..^1];
            }

            if (!url.IsEmpty && Push(found, max, new(element, attribute, url.ToString(), offset)))
            {
                return true;
            }

            // The descriptors run to the next comma.
            var comma = value[i..].IndexOf(',');
            i = comma < 0 ? value.Length : i + comma + 1;
        }

        return false;
    }

    private static bool Push(List<RawHtmlReference> found, int max, RawHtmlReference reference)
    {
        if (found.Count >= max)
        {
            return true;
        }

        found.Add(reference);
        return false;
    }

    // Reads a quoted or unquoted value; keeps at most MaxValueLength + 1 characters (one over marks "too long").
    private static ReadOnlySpan<char> ReadValue(ReadOnlySpan<char> html, ref int i, out bool cut)
    {
        cut = false;
        if (i >= html.Length)
        {
            return default;
        }

        int from;
        int to;
        if (html[i] is '"' or '\'')
        {
            var quote = html[i];
            from = ++i;
            var close = html[from..].IndexOf(quote);
            to = close < 0 ? html.Length : from + close;
            i = close < 0 ? html.Length : to + 1;
        }
        else
        {
            from = i;
            while (i < html.Length && html[i] != '>' && !char.IsWhiteSpace(html[i]))
            {
                i++;
            }

            to = i;
        }

        if (to - from > MaxValueLength)
        {
            cut = true;
            to = from + MaxValueLength + 1;
        }

        return html[from..to];
    }

    // After "<!", "<?" or "</": a comment and CDATA end at their own marker, anything else at the next '>'.
    private static int SkipSpecial(ReadOnlySpan<char> html, int i)
    {
        var rest = html[i..];
        var end =
            rest.StartsWith("!--", StringComparison.Ordinal) ? Find(rest, "-->", 3)
            : rest.StartsWith("![CDATA[", StringComparison.Ordinal) ? Find(rest, "]]>", 8)
            : Find(rest, ">", 1);
        return end < 0 ? html.Length : i + end;
    }

    private static int Find(ReadOnlySpan<char> rest, string marker, int skip)
    {
        var at = rest[skip..].IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? -1 : skip + at + marker.Length;
    }

    private static int SkipRawText(ReadOnlySpan<char> html, int i, ReadOnlySpan<char> name)
    {
        var from = i;
        while (from < html.Length)
        {
            var at = html[from..].IndexOf("</", StringComparison.Ordinal);
            if (at < 0)
            {
                return html.Length;
            }

            var tag = from + at + 2;
            if (html[tag..].StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                return tag;
            }

            from = tag;
        }

        return html.Length;
    }

    private static bool IsNameEnd(char c) => char.IsWhiteSpace(c) || c is '>' or '/';

    private static (string Element, string[] Attributes)? RuleOf(ReadOnlySpan<char> name)
    {
        foreach (var rule in Rules)
        {
            if (name.Equals(rule.Element, StringComparison.OrdinalIgnoreCase))
            {
                return rule;
            }
        }

        return null;
    }

    private static int IndexOf(string[] attributes, ReadOnlySpan<char> attribute)
    {
        for (var i = 0; i < attributes.Length; i++)
        {
            if (attribute.Equals(attributes[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
