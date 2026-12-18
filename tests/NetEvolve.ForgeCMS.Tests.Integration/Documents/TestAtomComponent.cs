namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>An Atom-like document with an empty <c>link</c> element and an empty <c>entry</c> element.</summary>
public sealed class TestAtomComponent : TestAtomSlot
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        builder.OpenElement(1, "feed");
        builder.AddAttribute(2, "xmlns", "http://www.w3.org/2005/Atom");
        builder.OpenElement(3, "link");
        builder.AddAttribute(4, "href", "https://example.test/feed.xml");
        builder.AddAttribute(5, "rel", "self");
        builder.CloseElement();
        builder.OpenElement(6, "entry");
        builder.CloseElement();
        builder.OpenElement(7, "title");
        builder.AddContent(8, Model.Text);
        builder.CloseElement();
        builder.CloseElement();
    }
}
