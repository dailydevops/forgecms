namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class LayoutHost : ComponentBase
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), typeof(SiteLayout));
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), NestedSlotTests.Layout);
        builder.CloseComponent();
    }
}
