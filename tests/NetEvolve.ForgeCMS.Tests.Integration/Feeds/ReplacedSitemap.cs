namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A host replacement of the sitemap slot.</summary>
public sealed class ReplacedSitemap : SitemapTemplate
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "replaced-sitemap");
        builder.AddContent(1, Model.Entries.Count);
        builder.CloseElement();
    }
}
