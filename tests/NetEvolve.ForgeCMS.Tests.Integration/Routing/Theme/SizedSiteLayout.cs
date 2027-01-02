namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A layout whose whole output has a given size.</summary>
public sealed class SizedSiteLayout : SiteLayout
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, new string('a', Services.GetRequiredService<OutputLength>().Value));
    }
}
