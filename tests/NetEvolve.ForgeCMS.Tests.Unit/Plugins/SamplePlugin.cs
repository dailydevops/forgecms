namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class SamplePlugin : IForgePlugin
{
    public string Name => "sample";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddDirective<WidgetStamp, WidgetStampComponent>("widget-stamp")
            .UseTemplate<WidgetPanel, WidgetPanelComponent>()
            .AddHeadContribution<MetaHead>()
            .AddContentSecurityPolicySource(
                ForgeContentSecurityPolicyDirective.FrameSource,
                "https://Widgets.Example.org"
            )
            .AddContentSecurityPolicySource(
                ForgeContentSecurityPolicyDirective.ImageSource,
                "https://img.example.org:8443"
            )
            .AddAdminNavigationItem("Sample <b>", "/plugins/sample/overview", 20);
    }
}
