namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>A replacement of <see cref="TestXmlComponent"/>, as a host or theme would register it.</summary>
public sealed class ReplacedXmlComponent : TestXmlSlot
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "replaced");
        builder.AddContent(1, Model.Text);
        builder.CloseElement();
    }
}
