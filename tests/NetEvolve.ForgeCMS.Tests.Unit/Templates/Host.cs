namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

public sealed class Host : ComponentBase
{
    [Parameter]
    public Type? Slot { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), Slot);
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), TemplateSlotEngineTests.Card);
        builder.CloseComponent();
    }
}
