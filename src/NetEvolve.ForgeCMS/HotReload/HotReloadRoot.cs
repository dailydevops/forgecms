namespace NetEvolve.ForgeCMS.HotReload;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The root of a page in Development: the theme layout, then the reload script tag. Not a slot.</summary>
internal sealed class HotReloadRoot : ComponentBase
{
    internal const string ScriptAddress = "/_forgecms/reload.js";

    [Parameter, EditorRequired]
    public required Type Slot { get; set; }

    [Parameter, EditorRequired]
    public required ForgeModel Model { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), Slot);
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), Model);
        builder.CloseComponent();
        builder.AddMarkupContent(3, $"<script src=\"{ScriptAddress}\" defer></script>");
    }
}
