namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="Navigation"/>.</summary>
public sealed class TestNavigation : Navigation
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "ul");
        foreach (var item in Model.Items)
        {
            builder.OpenElement(1, "li");
            builder.OpenElement(2, "a");
            builder.AddAttribute(3, "href", item.Url.OriginalString);
            builder.AddContent(4, item.Title);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
