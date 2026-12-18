namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

/// <summary>An admin page of the sample plugin; the only routable component of the test assembly.</summary>
[Route("/plugins/sample/overview")]
public sealed class SampleAdminPage : ComponentBase
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "h1");
        builder.AddContent(1, "Sample plugin overview");
        builder.CloseElement();
    }
}
