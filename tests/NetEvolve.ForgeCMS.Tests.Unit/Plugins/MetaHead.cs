namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class MetaHead : HeadContribution
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "meta");
        builder.AddAttribute(1, "name", "probe");
        builder.AddAttribute(2, "content", Model.Description);
        builder.CloseElement();
        builder.OpenElement(3, "title");
        builder.AddContent(4, Model.Description);
        builder.CloseElement();
    }
}
