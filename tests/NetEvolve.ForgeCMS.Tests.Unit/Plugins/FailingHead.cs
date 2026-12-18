namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class FailingHead : HeadContribution
{
    protected override void BuildRenderTree(RenderTreeBuilder builder) =>
        throw new InvalidOperationException("synthetic head failure");
}
