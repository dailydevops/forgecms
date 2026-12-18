namespace NetEvolve.ForgeCMS.Taxonomy;

using System.Globalization;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The core default of the <see cref="TermOverview"/> slot: a heading and a list of links. It is a C# render-tree component
/// because the core project has no Razor SDK. Every text and every attribute value is added as a string, which the renderer
/// encodes; no markup string is ever written.
/// </summary>
internal sealed class DefaultTermOverview : TermOverview
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.OpenElement(0, "section");
        builder.AddAttribute(1, "class", "forge-term-overview");
        builder.OpenElement(2, "h1");
        builder.AddContent(3, Model.Title);
        builder.CloseElement();
        builder.OpenElement(4, "ul");
        foreach (var term in Model.Terms)
        {
            builder.OpenElement(5, "li");
            builder.OpenElement(6, "a");
            builder.AddAttribute(7, "href", term.Url.OriginalString);
            builder.AddContent(8, term.Name);
            builder.CloseElement();
            if (term.Count is { } count)
            {
                builder.AddContent(9, " (" + count.ToString(CultureInfo.InvariantCulture) + ")");
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }
}
