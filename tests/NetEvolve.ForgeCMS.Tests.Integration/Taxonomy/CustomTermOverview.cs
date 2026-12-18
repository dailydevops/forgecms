namespace NetEvolve.ForgeCMS.Tests.Integration.Taxonomy;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A host component for the term overview.</summary>
public sealed class CustomTermOverview : TermOverview
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddContent(1, $"custom overview of {Model.Terms.Count} terms");
        builder.CloseElement();
    }
}
