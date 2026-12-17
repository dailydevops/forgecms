namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

public sealed class DirectiveSlotHost : ComponentBase
{
    [Parameter]
    public Type? Slot { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), Slot);
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), new NoContentModel("t"));
        builder.CloseComponent();
    }
}
