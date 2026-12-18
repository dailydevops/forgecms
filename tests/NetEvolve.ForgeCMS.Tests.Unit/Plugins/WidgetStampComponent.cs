namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class WidgetStampComponent : WidgetStamp
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, "stamp:" + Model.Title);
    }
}
