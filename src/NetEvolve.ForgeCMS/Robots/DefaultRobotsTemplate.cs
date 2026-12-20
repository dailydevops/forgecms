namespace NetEvolve.ForgeCMS.Robots;

using System.Text;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The core default of the <see cref="RobotsTemplate"/> slot: one <c>User-agent</c> block per group, then the <c>Sitemap</c> line, one directive per line with
/// LF. It writes only what the model holds. The text is added as markup content on purpose: the output is plain text, which
/// must not be HTML-encoded (a path may contain <c>&amp;</c>), and the core has checked every value in the model to be printable ASCII.
/// </summary>
internal sealed class DefaultRobotsTemplate : RobotsTemplate
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var text = new StringBuilder();
        foreach (var group in Model.Groups)
        {
            _ = text.Append("User-agent: ").Append(group.UserAgent).Append('\n');
            foreach (var rule in group.Rules)
            {
                _ = text.Append(rule.Kind == RobotsRuleKind.Allow ? "Allow: " : "Disallow: ")
                    .Append(rule.Path)
                    .Append('\n');
            }

            _ = text.Append('\n');
        }

        if (Model.SitemapUrl is { } sitemap)
        {
            _ = text.Append("Sitemap: ").Append(sitemap.AbsoluteUri).Append('\n');
        }

        builder.AddMarkupContent(0, text.ToString());
    }
}
