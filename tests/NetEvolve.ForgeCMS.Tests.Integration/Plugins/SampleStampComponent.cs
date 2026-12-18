namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class SampleStampComponent : SampleStamp
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "span");
        builder.AddAttribute(1, "class", "sample-stamp");
        builder.AddContent(2, "stamp:" + Model.Title);
        builder.OpenComponent<ForgeTemplate>(3);
        builder.AddAttribute(4, nameof(ForgeTemplate.Slot), typeof(SampleBanner));
        builder.AddAttribute(5, nameof(ForgeTemplate.Model), Model);
        builder.CloseComponent();
        builder.CloseElement();
    }
}
