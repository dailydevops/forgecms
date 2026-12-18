namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>An XML document with a declaration, the way a sitemap or feed component writes it.</summary>
public sealed class TestXmlComponent : TestXmlSlot
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        builder.OpenElement(1, "urlset");
        builder.AddAttribute(2, "xmlns", "http://www.sitemaps.org/schemas/sitemap/0.9");
        builder.OpenElement(3, "url");
        builder.OpenElement(4, "loc");
        builder.AddContent(5, Model.Text);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
