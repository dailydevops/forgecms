namespace NetEvolve.ForgeCMS.Authors;

using System.Globalization;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The core default of the <see cref="AuthorOverview"/> slot: a heading and a list of links with the number of items. It is a
/// C# render-tree component because the core project has no Razor SDK. Every text and every attribute value is added as a
/// string, which the renderer encodes; no markup string is ever written.
/// </summary>
internal sealed class DefaultAuthorOverview : AuthorOverview
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.OpenElement(0, "section");
        builder.AddAttribute(1, "class", "forge-author-overview");
        builder.OpenElement(2, "h1");
        builder.AddContent(3, "Authors");
        builder.CloseElement();
        builder.OpenElement(4, "ul");
        foreach (var author in Model.Authors)
        {
            builder.OpenElement(5, "li");
            builder.OpenElement(6, "a");
            builder.AddAttribute(7, "href", author.Url.OriginalString);
            builder.AddContent(8, author.Name);
            builder.CloseElement();
            builder.AddContent(9, " (" + author.Count.ToString(CultureInfo.InvariantCulture) + ")");
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }
}
