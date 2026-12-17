namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="Footer"/>.</summary>
public sealed class TestFooter : Footer
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "small");
        builder.AddContent(1, Model.SiteTitle);
        builder.CloseElement();
        builder.OpenComponent<ForgeTemplate>(2);
        builder.AddAttribute(3, nameof(ForgeTemplate.Slot), typeof(Navigation));
        builder.AddAttribute(4, nameof(ForgeTemplate.Model), Model.Navigation);
        builder.CloseComponent();
    }
}
