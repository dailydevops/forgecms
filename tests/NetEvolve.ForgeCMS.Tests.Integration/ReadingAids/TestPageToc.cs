namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TestPageToc : PageToc
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "nav");
        builder.AddAttribute(1, "class", "toc");
        foreach (var entry in Model.Entries)
        {
            builder.OpenElement(2, "a");
            builder.AddAttribute(3, "href", "#" + entry.Id);
            builder.AddAttribute(4, "data-level", entry.Level);
            builder.AddContent(5, entry.Text);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
