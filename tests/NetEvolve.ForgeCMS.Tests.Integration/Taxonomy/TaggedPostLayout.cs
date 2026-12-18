namespace NetEvolve.ForgeCMS.Tests.Integration.Taxonomy;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A post layout that shows the terms of the model, to test what the core puts there.</summary>
public sealed class TaggedPostLayout : PostLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.OpenElement(1, "h1");
        builder.AddContent(2, Model.Title);
        builder.CloseElement();
        Terms(builder, "tags", Model.Tags);
        Terms(builder, "categories", Model.Categories);
        builder.CloseElement();
    }

    private static void Terms(RenderTreeBuilder builder, string kind, IReadOnlyList<TermItem> terms)
    {
        builder.OpenElement(10, "ul");
        builder.AddAttribute(11, "class", kind);
        foreach (var term in terms)
        {
            builder.OpenElement(12, "li");
            builder.OpenElement(13, "a");
            builder.AddAttribute(14, "href", term.Url.OriginalString);
            builder.AddContent(15, term.Name);
            builder.CloseElement();
            builder.AddContent(16, $"[{term.Count}]");
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
