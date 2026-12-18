namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class SampleHead : HeadContribution
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "meta");
        builder.AddAttribute(1, "name", "sample-plugin");
        builder.AddAttribute(2, "content", "on");
        builder.CloseElement();
    }
}
