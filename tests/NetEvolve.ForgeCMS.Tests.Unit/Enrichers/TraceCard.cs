namespace NetEvolve.ForgeCMS.Tests.Unit.Enrichers;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TraceCard : PostCard
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, "trace:" + Model.GetExtension<EnrichmentTrace>()?.Value);
    }
}
