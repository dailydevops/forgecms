namespace NetEvolve.ForgeCMS.ReadingAids;

using System.Net;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Reads the rendered, cached HTML of a page once, front to back, without a package and without a regular expression:
/// every step moves forward, so the time is linear and no markup, however broken, makes it hang or throw. Heading
/// text is plain text (tags removed, entities decoded) and is never encoded here; the template encodes it when it
/// writes it. An id is taken only when it matches a safe pattern.
/// </summary>
internal static class RenderedHtml
{
    /// <summary>The most entries of a table of contents.</summary>
    internal const int MaxEntries = 100;

    /// <summary>The most characters of one entry.</summary>
    internal const int MaxEntryLength = 200;

    /// <summary>The words per minute the reading time is based on.</summary>
    internal const int WordsPerMinute = 200;

    private const int MaxIdLength = 100;

    private static readonly string[] InlineTags =
    [
        "a",
        "abbr",
        "b",
        "bdi",
        "bdo",
        "cite",
        "code",
        "data",
        "del",
        "dfn",
        "em",
        "i",
        "ins",
        "kbd",
        "mark",
        "q",
        "s",
        "samp",
        "small",
        "span",
        "strong",
        "sub",
        "sup",
        "time",
        "u",
        "var",
    ];

    internal static HtmlScan Scan(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return new Scanner(html).Run();
    }

    /// <summary>Gets the reading time of a text of the given size; <see langword="null"/> for no words.</summary>
    internal static ReadingTimeModel? ReadingTime(int words) =>
        words <= 0 ? null : new ReadingTimeModel(Math.Max(1, (words + WordsPerMinute - 1) / WordsPerMinute), words);

    // A letter or digit first, then the characters an id of the renderer (and a hand-written one) uses; no colon is
    // needed, so the id stays safe in a fragment link and in an attribute.
    private static bool IsSafeId(string id)
    {
        if (id.Length is 0 or > MaxIdLength || !char.IsAsciiLetterOrDigit(id[0]))
        {
            return false;
        }

        foreach (var c in id)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class Scanner(string html)
    {
        private readonly List<TocEntry> _headings = [];
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
        private readonly StringBuilder _text = new();
        private int _words;
        private bool _inWord;
        private bool _counted;
        private bool _cut;
        private bool _collecting;
        private int _level;
        private string? _id;
        private bool _lastSpace;

        internal HtmlScan Run()
        {
            var n = html.Length;
            var i = 0;
            while (i < n)
            {
                var lt = html.IndexOf('<', i, StringComparison.Ordinal);
                if (lt < 0)
                {
                    AddText(html.AsSpan(i));
                    break;
                }

                AddText(html.AsSpan(i, lt - i));
                i = Markup(lt);
            }

            return new HtmlScan(_headings, _words, _cut);
        }

        // Handles what starts at the '<' at index lt and returns where to go on; always greater than lt.
        private int Markup(int lt)
        {
            var n = html.Length;
            var next = lt + 1 < n ? html[lt + 1] : '\0';
            if (next == '!' || next == '?')
            {
                return SkipDeclaration(lt, next);
            }

            if (next == '/' && lt + 2 < n && char.IsAsciiLetter(html[lt + 2]))
            {
                return CloseTag(lt + 2);
            }

            if (char.IsAsciiLetter(next))
            {
                return OpenTag(lt + 1);
            }

            // A '<' that starts no tag is text.
            AddText("<");
            return lt + 1;
        }

        private int SkipDeclaration(int lt, char kind)
        {
            if (kind == '!' && html.AsSpan(lt).StartsWith("<!--", StringComparison.Ordinal))
            {
                var close = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                return close < 0 ? html.Length : close + 3;
            }

            var end = html.IndexOf('>', lt + 2, StringComparison.Ordinal);
            return end < 0 ? html.Length : end + 1;
        }

        private int CloseTag(int nameStart)
        {
            var p = nameStart;
            while (p < html.Length && char.IsAsciiLetterOrDigit(html[p]))
            {
                p++;
            }

            var name = html.AsSpan(nameStart, p - nameStart);
            if (_collecting && IsHeading(name))
            {
                FinishHeading();
            }

            Boundary(name);

            var end = html.IndexOf('>', p, StringComparison.Ordinal);
            return end < 0 ? html.Length : end + 1;
        }

        private int OpenTag(int nameStart)
        {
            var n = html.Length;
            var p = nameStart;
            while (p < n && char.IsAsciiLetterOrDigit(html[p]))
            {
                p++;
            }

            var name = html.AsSpan(nameStart, p - nameStart);
            var level = IsHeading(name) ? name[1] - '0' : 0;
            Boundary(name);
            var wantId = !_collecting && level is >= 2 and <= 4;
            string? id = null;
            while (p < n)
            {
                while (p < n && (char.IsWhiteSpace(html[p]) || html[p] == '/'))
                {
                    p++;
                }

                if (p >= n)
                {
                    break;
                }

                if (html[p] == '>')
                {
                    p++;
                    break;
                }

                var a = p;
                while (p < n && !char.IsWhiteSpace(html[p]) && html[p] is not ('=' or '/' or '>'))
                {
                    p++;
                }

                if (p == a)
                {
                    // A stray '=': skip it, so every round moves forward.
                    p++;
                    continue;
                }

                var attribute = html.AsSpan(a, p - a);
                while (p < n && char.IsWhiteSpace(html[p]))
                {
                    p++;
                }

                if (p >= n || html[p] != '=')
                {
                    continue;
                }

                p++;
                while (p < n && char.IsWhiteSpace(html[p]))
                {
                    p++;
                }

                int start,
                    end;
                if (p < n && html[p] is '"' or '\'')
                {
                    start = p + 1;
                    end = html.IndexOf(html[p], start, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        end = n;
                        p = n;
                    }
                    else
                    {
                        p = end + 1;
                    }
                }
                else
                {
                    start = p;
                    while (p < n && !char.IsWhiteSpace(html[p]) && html[p] != '>')
                    {
                        p++;
                    }

                    end = p;
                }

                if (wantId && id is null && attribute.Equals("id", StringComparison.OrdinalIgnoreCase))
                {
                    id = end - start <= MaxIdLength ? html.Substring(start, end - start) : string.Empty;
                }
            }

            if (name.Equals("script", StringComparison.OrdinalIgnoreCase))
            {
                return SkipRawText(p, "</script");
            }

            if (name.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                return SkipRawText(p, "</style");
            }

            if (wantId)
            {
                _collecting = true;
                _level = level;
                _id = id;
                _ = _text.Clear();
                _lastSpace = true;
            }

            return p;
        }

        private int SkipRawText(int from, string close)
        {
            var end = html.IndexOf(close, from, StringComparison.OrdinalIgnoreCase);
            return end < 0 ? html.Length : end;
        }

        // A tag that is not inline text ends the word before it, so "</p><p>" never glues two words together.
        private void Boundary(ReadOnlySpan<char> name)
        {
            foreach (var inline in InlineTags)
            {
                if (name.Equals(inline, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            _inWord = false;
            Append(' ');
        }

        private static bool IsHeading(ReadOnlySpan<char> name) =>
            name.Length == 2 && (name[0] is 'h' or 'H') && name[1] is >= '1' and <= '6';

        private void FinishHeading()
        {
            _collecting = false;
            var text = _text.ToString().TrimEnd();
            if (text.Length == 0 || _id is null || !IsSafeId(_id) || _ids.Contains(_id))
            {
                return;
            }

            if (_headings.Count >= MaxEntries)
            {
                _cut = true;
                return;
            }

            if (text.Length > MaxEntryLength)
            {
                // Never cut a surrogate pair in half.
                var length = char.IsHighSurrogate(text[MaxEntryLength - 1]) ? MaxEntryLength - 1 : MaxEntryLength;
                text = text[..length].TrimEnd();
                _cut = true;
            }

            _ = _ids.Add(_id);
            _headings.Add(new TocEntry(_id, text, _level));
        }

        private void AddText(ReadOnlySpan<char> segment)
        {
            if (segment.IsEmpty)
            {
                return;
            }

            var text = segment.Contains('&') ? WebUtility.HtmlDecode(segment.ToString()) : segment.ToString();
            foreach (var c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    _inWord = false;
                    Append(' ');
                    continue;
                }

                if (!_inWord)
                {
                    _inWord = true;
                    _counted = false;
                }

                if (!_counted && char.IsLetterOrDigit(c))
                {
                    _words++;
                    _counted = true;
                }

                Append(c);
            }
        }

        // Heading text: whitespace collapsed on the fly, and never more than one character beyond the limit.
        private void Append(char c)
        {
            if (!_collecting || _text.Length > MaxEntryLength)
            {
                return;
            }

            if (c == ' ')
            {
                if (_lastSpace)
                {
                    return;
                }

                _lastSpace = true;
            }
            else
            {
                _lastSpace = false;
            }

            _ = _text.Append(c);
        }
    }
}
