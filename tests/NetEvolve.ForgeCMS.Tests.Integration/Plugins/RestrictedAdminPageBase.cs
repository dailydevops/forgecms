namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Carries the required right; the routable page inherits it (the attribute is inherited).</summary>
[RequiresAdminRight(CmsRight.ManageSettings)]
public abstract class RestrictedAdminPageBase : ComponentBase
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "h1");
        builder.AddContent(1, "Sample restricted page");
        builder.CloseElement();
    }
}
