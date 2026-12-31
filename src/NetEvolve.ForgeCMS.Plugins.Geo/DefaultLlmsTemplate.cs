namespace NetEvolve.ForgeCMS.Plugins.Geo;

using System.Text;
using Microsoft.AspNetCore.Components.Rendering;

/// <summary>
/// The default component of <see cref="LlmsTemplate"/>: the llms.txt Markdown outline. The text is written as markup content because
/// <c>HtmlRenderer</c> would encode a line feed; every value is cleaned first (no line breaks or control characters, link brackets escaped).
/// </summary>
internal sealed class DefaultLlmsTemplate : LlmsTemplate
{
    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var text = new StringBuilder("# ").Append(Clean(Model.SiteName)).Append('\n');
        if (Model.Description is { Length: > 0 } description)
        {
            _ = text.Append("\n> ").Append(Clean(description)).Append('\n');
        }

        foreach (var section in Model.Sections)
        {
            _ = text.Append("\n## ").Append(Clean(section.Name)).Append('\n').Append('\n');
            foreach (var link in section.Links)
            {
                _ = text.Append("- [")
                    .Append(
                        Clean(link.Title)
                            .Replace("[", "\\[", StringComparison.Ordinal)
                            .Replace("]", "\\]", StringComparison.Ordinal)
                    )
                    .Append("](")
                    .Append(link.Url.OriginalString)
                    .Append(")\n");
            }
        }

        builder.AddMarkupContent(0, text.ToString());
    }

    private static string Clean(string value)
    {
        var cleaned = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            _ = cleaned.Append(char.IsControl(c) ? ' ' : c);
        }

        return string.Join(' ', cleaned.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
