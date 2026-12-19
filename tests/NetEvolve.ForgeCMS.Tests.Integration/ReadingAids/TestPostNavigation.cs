namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TestPostNavigation : PostNavigation
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "nav");
        builder.AddAttribute(1, "class", "post-nav");
        builder.AddContent(2, Link("prev", Model.Previous));
        builder.AddContent(3, Link("next", Model.Next));
        builder.CloseElement();
    }

    private static RenderFragment Link(string rel, NavigationItem? item) =>
        builder =>
        {
            if (item is null)
            {
                return;
            }

            builder.OpenElement(0, "a");
            builder.AddAttribute(1, "rel", rel);
            builder.AddAttribute(2, "href", item.Url.OriginalString);
            builder.AddContent(3, item.Title);
            builder.CloseElement();
        };
}
