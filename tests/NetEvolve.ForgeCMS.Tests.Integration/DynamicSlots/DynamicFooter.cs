namespace NetEvolve.ForgeCMS.Tests.Integration.DynamicSlots;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A footer that shows a new number on every render and the site title of its model.</summary>
public sealed class DynamicFooter : Footer
{
    [Inject]
    private DynamicStamp Stamp { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "small");
        builder.AddContent(1, $"stamp:{Stamp.Next()}:{Model.SiteTitle}");
        builder.CloseElement();
    }
}
