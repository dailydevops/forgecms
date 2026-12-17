namespace NetEvolve.ForgeCMS.Tests.Unit.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class ReplacementHeader : Header
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, $"[replaced-header:{Model.SiteTitle}]");
    }
}
