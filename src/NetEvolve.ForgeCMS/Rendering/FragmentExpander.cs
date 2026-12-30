namespace NetEvolve.ForgeCMS.Rendering;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>
/// Expands the directive placeholders of a rendered Markdown fragment into theme components. One instance serves one
/// page: at most <see cref="MaxDepth"/> nesting levels and <see cref="MaxDirectives"/> directives; the rest is emitted
/// as text with one warning. Markup that still contains the placeholder tag after that is emitted as text as well, so
/// a placeholder that was not written by the directive renderer has no effect.
/// </summary>
internal sealed partial class FragmentExpander(
    DirectiveRegistry registry,
    ILogger logger,
    string? language = null,
    RenderWarnings? warnings = null
)
{
    internal const int MaxDepth = 8;
    internal const int MaxDirectives = 256;

    private int _count;
    private bool _warned;

    internal RenderFragment Expand(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return builder => Write(builder, html, 1);
    }

    private void Write(RenderTreeBuilder builder, string html, int depth)
    {
        var position = 0;
        foreach (var placeholder in DirectivePlaceholders.Enumerate(html))
        {
            Markup(builder, html[position..placeholder.Start]);
            position = placeholder.Start + placeholder.Length;

            var overLimit = depth > MaxDepth || ++_count > MaxDirectives;
            var bound = overLimit
                ? null
                : registry.Resolve(placeholder, inner => Write(inner, placeholder.InnerHtml, depth + 1), language);
            if (bound is null)
            {
                if (overLimit)
                {
                    WarnOnce();
                }

                builder.AddContent(1, html.Substring(placeholder.Start, placeholder.Length));
                continue;
            }

            builder.OpenComponent<ForgeTemplate>(2);
            builder.AddAttribute(3, nameof(ForgeTemplate.Slot), bound.Slot);
            builder.AddAttribute(4, nameof(ForgeTemplate.Model), bound.Model);
            builder.CloseComponent();
        }

        Markup(builder, html[position..]);
    }

    private void Markup(RenderTreeBuilder builder, string html)
    {
        if (html.Length == 0)
        {
            return;
        }

        if (html.Contains("<forge-directive", StringComparison.OrdinalIgnoreCase))
        {
            WarnOnce();
            builder.AddContent(1, html);
            return;
        }

        builder.AddMarkupContent(0, html);
    }

    private void WarnOnce()
    {
        if (!_warned)
        {
            _warned = true;
            LogLimit(logger, MaxDepth, MaxDirectives);
            warnings?.Add(
                ContentDiagnosticCodes.DirectiveLimit,
                $"The page exceeds {MaxDepth} directive levels or {MaxDirectives} directives, or contains a directive placeholder that no directive wrote; the rest is rendered as text.",
                ContentDiagnosticArguments.Of(
                    ("maxDepth", MaxDepth.ToString(CultureInfo.InvariantCulture)),
                    ("maxDirectives", MaxDirectives.ToString(CultureInfo.InvariantCulture))
                )
            );
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A page exceeds {MaxDepth} directive levels or {MaxDirectives} directives, or contains a directive placeholder that no directive wrote; the rest is rendered as text."
    )]
    private static partial void LogLimit(ILogger logger, int maxDepth, int maxDirectives);
}
