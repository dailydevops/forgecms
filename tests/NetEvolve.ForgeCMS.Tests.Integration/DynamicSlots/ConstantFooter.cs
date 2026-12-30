namespace NetEvolve.ForgeCMS.Tests.Integration.DynamicSlots;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A footer whose output never changes.</summary>
public sealed class ConstantFooter : Footer
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, "constant");
    }
}
