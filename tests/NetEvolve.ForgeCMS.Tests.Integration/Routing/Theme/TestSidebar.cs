namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="Sidebar"/>.</summary>
public sealed class TestSidebar : Sidebar
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenComponent<ForgeTemplate>(0);
        builder.AddAttribute(1, nameof(ForgeTemplate.Slot), typeof(Navigation));
        builder.AddAttribute(2, nameof(ForgeTemplate.Model), Model.Navigation);
        builder.CloseComponent();
    }
}
