namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A site layout like the test theme's, but with the head contributions of the plugins.</summary>
public sealed class HeadSiteLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.OpenElement(2, "head");
        builder.OpenElement(3, "title");
        builder.AddContent(4, Model.PageTitle);
        builder.CloseElement();
        builder.OpenComponent<HeadContributions>(5);
        builder.AddAttribute(6, nameof(HeadContributions.Model), Model.Head);
        builder.CloseComponent();
        builder.CloseElement();
        builder.OpenElement(7, "body");
        builder.AddContent(8, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
    }
}
