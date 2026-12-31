namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Plugins.Geo;

/// <summary>A host replacement of the <c>/llms.txt</c> component.</summary>
public sealed class ReplacedLlmsTemplate : LlmsTemplate
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "replaced");
    }
}
