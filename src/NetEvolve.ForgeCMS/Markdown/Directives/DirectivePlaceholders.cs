namespace NetEvolve.ForgeCMS.Markdown.Directives;

using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Finds directive placeholders in a rendered Markdown fragment. The renderer writes
/// <c>&lt;forge-directive name="note" attr-kind="warning"&gt;inner HTML&lt;/forge-directive&gt;</c>; attribute values are
/// HTML-encoded, so a tag never contains a raw <c>&gt;</c>.
/// </summary>
public static partial class DirectivePlaceholders
{
    private const string Open = "<" + DirectiveSyntax.Tag + " ";
    private const string Close = "</" + DirectiveSyntax.Tag + ">";

    /// <summary>Enumerates the top-level placeholders of a fragment in document order. Nested ones are inside <see cref="DirectivePlaceholder.InnerHtml"/>.</summary>
    /// <param name="fragment">The HTML fragment produced by the Markdown renderer.</param>
    /// <returns>The placeholders; malformed or unclosed ones are skipped.</returns>
    public static IReadOnlyList<DirectivePlaceholder> Enumerate(string fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        var found = new List<DirectivePlaceholder>();
        var position = 0;
        while (true)
        {
            var start = fragment.IndexOf(Open, position, StringComparison.Ordinal);
            if (start < 0)
            {
                return found;
            }

            var tagEnd = fragment.IndexOf('>', start, StringComparison.Ordinal);
            var closeStart = tagEnd < 0 ? -1 : FindClose(fragment, tagEnd + 1);
            if (closeStart < 0)
            {
                return found;
            }

            var tag = fragment.AsSpan(start + Open.Length, tagEnd - start - Open.Length);
            var end = closeStart + Close.Length;
            if (TryParseAttributes(tag.ToString(), out var name, out var attributes))
            {
                found.Add(
                    new DirectivePlaceholder(
                        name,
                        attributes,
                        fragment.Substring(tagEnd + 1, closeStart - tagEnd - 1),
                        start,
                        end - start
                    )
                );
            }

            position = end;
        }
    }

    // Returns the index of the closing tag that matches an already opened placeholder, or -1.
    private static int FindClose(string fragment, int from)
    {
        var depth = 1;
        var position = from;
        while (true)
        {
            var close = fragment.IndexOf(Close, position, StringComparison.Ordinal);
            if (close < 0)
            {
                return -1;
            }

            var open = fragment.IndexOf(Open, position, close - position, StringComparison.Ordinal);
            if (open < 0)
            {
                if (--depth == 0)
                {
                    return close;
                }

                position = close + Close.Length;
            }
            else
            {
                depth++;
                position = open + Open.Length;
            }
        }
    }

    private static bool TryParseAttributes(string tag, out string name, out Dictionary<string, string> attributes)
    {
        name = string.Empty;
        attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AttributeRegex().Matches(tag))
        {
            var key = match.Groups[1].Value;
            var value = WebUtility.HtmlDecode(match.Groups[2].Value);
            if (key == "name" && name.Length == 0)
            {
                name = value;
            }
            else if (key.StartsWith(DirectiveSyntax.AttributePrefix, StringComparison.Ordinal))
            {
                attributes[key[DirectiveSyntax.AttributePrefix.Length..]] = value;
            }
        }

        return DirectiveSyntax.IsValidName(name);
    }

    [GeneratedRegex("([A-Za-z][A-Za-z0-9-]*)=\"([^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex AttributeRegex();
}
