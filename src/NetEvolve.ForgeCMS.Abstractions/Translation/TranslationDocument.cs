namespace NetEvolve.ForgeCMS.Abstractions.Translation;

using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Splits front matter values and a Markdown body into the plain text segments a provider translates, and puts the translations back.
/// Never sent to a provider: fenced code blocks, directive lines (<c>:::name</c>), link reference definitions, table separator rows,
/// front matter keys (only values are given), inline code, URLs and link destinations, HTML tags, template syntax
/// (<c>{{ }}</c>, <c>{% %}</c>, <c>{# #}</c>), emphasis markers, table pipes, list, quote and heading markers, and text without a letter.
/// Reassembling the unchanged segments yields the original text exactly.
/// </summary>
/// <remarks>
/// Segments are cut at protected syntax and at line breaks, so a sentence around inline code or a link is translated in pieces:
/// the structure is safe, the word order across a protected token is the cost. Indented code blocks are not recognised.
/// </remarks>
public sealed partial class TranslationDocument
{
    // Each run is a list of parts; literal parts are kept as they are, translatable parts are replaced by one translated segment each.
    private readonly List<List<(string Text, bool Translatable)>> _values;
    private readonly List<(string Text, bool Translatable)> _body;

    private TranslationDocument(
        List<List<(string Text, bool Translatable)>> values,
        List<(string Text, bool Translatable)> body
    )
    {
        _values = values;
        _body = body;
        Segments = [.. values.SelectMany(v => v).Concat(body).Where(p => p.Translatable).Select(p => p.Text)];
    }

    /// <summary>Gets the text segments to translate: those of the front matter values first, then those of the body, in document order. Never empty or whitespace.</summary>
    public IReadOnlyList<string> Segments { get; }

    [GeneratedRegex(@"^\s*(`{3,}|~{3,})", RegexOptions.CultureInvariant)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^\s*:::", RegexOptions.CultureInvariant)]
    private static partial Regex Directive();

    [GeneratedRegex(@"^\s*\[[^\]\r\n]+\]:\s", RegexOptions.CultureInvariant)]
    private static partial Regex Reference();

    [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TableSeparator();

    [GeneratedRegex(
        @"^\s*(?:>\s*)*(?:(?:[-*+]|\d{1,9}[.)])\s+)?(?:#{1,6}\s+)?(?:\[[ xX]\]\s+)?",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex LinePrefix();

    // Inline code, template syntax, link destinations, autolinks and bare URLs, HTML tags, emphasis markers, brackets, table pipes.
    [GeneratedRegex(
        @"`+[^`\r\n]*`+|\{\{.*?\}\}|\{%.*?%\}|\{#.*?#\}|\]\([^)\r\n]*\)|\]\[[^\]\r\n]*\]|<[^>\s][^>\r\n]*>|(?:https?|ftp)://[^\s<>)\]]+|www\.[^\s<>)\]]+|\*+|~~|\||\[|\]",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Protected();

    /// <summary>Creates a document.</summary>
    /// <param name="frontMatterValues">The translatable front matter values (not the keys), in an order the caller keeps for <see cref="Reassemble"/>.</param>
    /// <param name="body">The Markdown body without front matter.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">An argument or a value is <see langword="null"/>.</exception>
    public static TranslationDocument Create(IReadOnlyList<string> frontMatterValues, string body)
    {
        ArgumentNullException.ThrowIfNull(frontMatterValues);
        ArgumentNullException.ThrowIfNull(body);

        var values = new List<List<(string, bool)>>();
        foreach (var value in frontMatterValues)
        {
            ArgumentNullException.ThrowIfNull(value);
            var parts = new List<(string, bool)>();
            AddInline(parts, value);
            values.Add(parts);
        }

        var bodyParts = new List<(string, bool)>();
        AddBody(bodyParts, body);
        return new(values, bodyParts);
    }

    /// <summary>Puts the translated segments back into the structure.</summary>
    /// <param name="translated">One translated text per element of <see cref="Segments"/>, in the same order.</param>
    /// <returns>The front matter values and the body.</returns>
    /// <exception cref="ArgumentException">The count differs from <see cref="Segments"/>, or an element is <see langword="null"/>.</exception>
    public TranslatedContent Reassemble(IReadOnlyList<string> translated)
    {
        ArgumentNullException.ThrowIfNull(translated);
        if (translated.Count != Segments.Count)
        {
            throw new ArgumentException(
                $"Expected {Segments.Count} translated segments, got {translated.Count}.",
                nameof(translated)
            );
        }

        var next = 0;
        string Join(List<(string Text, bool Translatable)> parts)
        {
            var sb = new StringBuilder();
            foreach (var (text, translatable) in parts)
            {
                _ = sb.Append(
                    translatable
                        ? translated[next++]
                            ?? throw new ArgumentException("A translated segment is null.", nameof(translated))
                        : text
                );
            }

            return sb.ToString();
        }

        var values = _values.Select(Join).ToArray();
        return new(values, Join(_body));
    }

    private static void AddBody(List<(string, bool)> parts, string body)
    {
        char fenceChar = default;
        var fenceLength = 0;
        var lines = body.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (i > 0)
            {
                parts.Add(("\n", false));
            }

            if (fenceLength > 0)
            {
                parts.Add((line, false));
                var trimmed = line.Trim();
                if (trimmed.Length >= fenceLength && trimmed.All(c => c == fenceChar))
                {
                    fenceLength = 0;
                }

                continue;
            }

            if (Fence().Match(line) is { Success: true } fence)
            {
                (fenceChar, fenceLength) = (fence.Groups[1].Value[0], fence.Groups[1].Length);
                parts.Add((line, false));
            }
            else if (Directive().IsMatch(line) || Reference().IsMatch(line) || TableSeparator().IsMatch(line))
            {
                parts.Add((line, false));
            }
            else
            {
                var prefix = LinePrefix().Match(line).Length;
                parts.Add((line[..prefix], false));
                AddInline(parts, line[prefix..]);
            }
        }
    }

    // Cuts text at protected syntax; the text in between becomes segments, trimmed, with the whitespace kept as literal.
    private static void AddInline(List<(string, bool)> parts, string text)
    {
        var position = 0;
        foreach (var match in Protected().EnumerateMatches(text))
        {
            AddFragment(parts, text[position..match.Index]);
            parts.Add((text.Substring(match.Index, match.Length), false));
            position = match.Index + match.Length;
        }

        AddFragment(parts, text[position..]);
    }

    private static void AddFragment(List<(string, bool)> parts, string fragment)
    {
        if (fragment.Length == 0)
        {
            return;
        }

        var core = fragment.Trim();
        if (!core.Any(char.IsLetter))
        {
            parts.Add((fragment, false));
            return;
        }

        var start = fragment.IndexOf(core, StringComparison.Ordinal);
        parts.Add((fragment[..start], false));
        parts.Add((core, true));
        parts.Add((fragment[(start + core.Length)..], false));
    }
}
