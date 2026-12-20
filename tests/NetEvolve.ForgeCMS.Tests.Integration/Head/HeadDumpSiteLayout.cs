namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A layout that writes the whole head model as encoded text into <c>pre#head</c>, followed by the page content.</summary>
public sealed class HeadDumpSiteLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "html");
        builder.OpenElement(1, "body");
        builder.OpenElement(2, "pre");
        builder.AddAttribute(3, "id", "head");
        builder.AddContent(4, HeadDump.Show(Model.Head));
        builder.CloseElement();
        builder.OpenElement(5, "main");
        builder.AddContent(6, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
