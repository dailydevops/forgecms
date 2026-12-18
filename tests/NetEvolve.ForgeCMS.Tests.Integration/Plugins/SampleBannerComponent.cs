namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components.Rendering;

public sealed class SampleBannerComponent : SampleBanner
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "em");
        builder.AddContent(1, "banner:" + Model.Title);
        builder.CloseElement();
    }
}
