namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class NestedLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "main");
        builder.AddContent(1, Model.Content);
        builder.CloseElement();
        builder.OpenComponent<ForgeTemplate>(2);
        builder.AddAttribute(3, nameof(ForgeTemplate.Slot), typeof(Footer));
        builder.AddAttribute(4, nameof(ForgeTemplate.Model), Model.Footer);
        builder.CloseComponent();
        builder.OpenComponent<ForgeTemplate>(5);
        builder.AddAttribute(6, nameof(ForgeTemplate.Slot), typeof(Header));
        builder.AddAttribute(7, nameof(ForgeTemplate.Model), Model.Header);
        builder.CloseComponent();
        builder.OpenComponent<ForgeTemplate>(8);
        builder.AddAttribute(9, nameof(ForgeTemplate.Slot), typeof(Navigation));
        builder.AddAttribute(10, nameof(ForgeTemplate.Model), Model.Navigation);
        builder.CloseComponent();
    }
}
