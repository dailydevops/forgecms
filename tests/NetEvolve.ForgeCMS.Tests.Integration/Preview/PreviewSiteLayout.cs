namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A layout that writes the preview flag into the body element and the page content.</summary>
public sealed class PreviewSiteLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<!DOCTYPE html>");
        builder.OpenElement(1, "html");
        builder.OpenElement(2, "body");
        builder.AddAttribute(3, "data-preview", Model.IsPreview ? "yes" : "no");
        builder.OpenElement(4, "nav");
        builder.OpenComponent<ForgeTemplate>(5);
        builder.AddAttribute(6, nameof(ForgeTemplate.Slot), typeof(Header));
        builder.AddAttribute(7, nameof(ForgeTemplate.Model), Model.Header);
        builder.CloseComponent();
        builder.CloseElement();
        builder.OpenElement(8, "main");
        builder.AddContent(9, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
