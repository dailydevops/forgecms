namespace NetEvolve.ForgeCMS.DynamicSlots;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Stands in for the component of <typeparamref name="TSlot"/> while a page is rendered for the cache.</summary>
internal sealed class DynamicSlotPlaceholder<TSlot> : ComponentBase
{
    // Passed by ForgeTemplate; the placeholder does not use it, the fill rebuilds the model.
    [Parameter]
    public ForgeModel? Model { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, DynamicSlotMarker.Of(typeof(TSlot)));
    }
}
