namespace NetEvolve.ForgeCMS.Rendering;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The content of a page: one slot with its model. It stays readable, so that the model can be taken from it again.</summary>
internal sealed record SlotCall(Type Slot, ForgeModel Model)
{
    internal void Render(RenderTreeBuilder builder)
    {
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), Slot);
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), Model);
        builder.CloseComponent();
    }
}
