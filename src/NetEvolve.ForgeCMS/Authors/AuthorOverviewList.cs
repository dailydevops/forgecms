namespace NetEvolve.ForgeCMS.Authors;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

/// <summary>
/// The overview of all authors: a heading and a list of links with the number of items. It is a C# render-tree component
/// because the core project has no Razor SDK. Every text and every attribute value is added as a string, which the
/// renderer encodes; no markup string is ever written.
/// </summary>
internal sealed class AuthorOverviewList : ComponentBase
{
    /// <summary>The authors: display name, site-relative address and number of items.</summary>
    [Parameter]
    public IReadOnlyList<(string Name, Uri Url, int Count)> Items { get; set; } = [];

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
        foreach (var (name, url, count) in Items)
        {
            builder.OpenElement(5, "li");
            builder.OpenElement(6, "a");
            builder.AddAttribute(7, "href", url.OriginalString);
            builder.AddContent(8, name);
            builder.CloseElement();
            builder.AddContent(9, " (" + count.ToString(CultureInfo.InvariantCulture) + ")");
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }
}
