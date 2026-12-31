namespace NetEvolve.ForgeCMS.Import.WordPress;

using System.Text;
using System.Text.RegularExpressions;
using ReverseMarkdown;

/// <summary>
/// Converts the HTML of a WordPress post to Markdown. Scripts, frames, styles and every unknown tag are dropped with their
/// content, so no raw HTML reaches the Markdown; links keep only <c>http</c>, <c>https</c>, <c>mailto</c>, <c>tel</c> and relative targets.
/// </summary>
internal static partial class HtmlToMarkdown
{
    private static readonly Converter Converter = CreateConverter();

    private static Converter CreateConverter()
    {
        var config = new Config
        {
            UnknownTags = Config.UnknownTagsOption.Drop,
            GithubFlavored = true,
            RemoveComments = true,
            SmartHrefHandling = true,
        };
        foreach (var scheme in new[] { "http", "https", "mailto", "tel", string.Empty })
        {
            _ = config.WhitelistUriSchemes.Add(scheme);
        }

        return new Converter(config);
    }

    /// <summary>Converts the HTML.</summary>
    /// <param name="html">The HTML; classic editor text without paragraph tags is accepted.</param>
    /// <param name="dropped">Receives the names of the dropped tags; use a case-insensitive set.</param>
    /// <returns>The Markdown.</returns>
    public static string Convert(string html, ISet<string> dropped)
    {
        foreach (Match m in Dropped().Matches(html))
        {
            _ = dropped.Add(m.Groups[1].Value);
        }

        return Converter.Convert(AutoParagraph(html)).Trim();
    }

    // The classic editor stores paragraphs as text separated by blank lines.
    private static string AutoParagraph(string html)
    {
        var builder = new StringBuilder();
        foreach (var chunk in BlankLine().Split(html.Replace("\r\n", "\n", StringComparison.Ordinal)))
        {
            var text = chunk.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            _ = BlockStart().IsMatch(text)
                ? builder.Append(text).Append('\n')
                : builder.Append("<p>").Append(text.Replace("\n", "<br>", StringComparison.Ordinal)).Append("</p>\n");
        }

        return builder.ToString();
    }

    [GeneratedRegex(
        @"<\s*(script|iframe|style|object|embed|form|noscript|svg|canvas)\b",
        RegexOptions.IgnoreCase,
        1000
    )]
    private static partial Regex Dropped();

    [GeneratedRegex(@"\n\s*\n", RegexOptions.None, 1000)]
    private static partial Regex BlankLine();

    [GeneratedRegex(
        @"^<\s*(p|div|h[1-6]|ul|ol|pre|blockquote|table|figure|hr|script|iframe|style)\b",
        RegexOptions.IgnoreCase,
        1000
    )]
    private static partial Regex BlockStart();
}
