namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TextSidebar : Sidebar
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, $"[sidebar:{Model.Navigation.Items.Count}]");
    }
}
