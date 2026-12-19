namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A sample plugin with a directive, a slot, a head contribution, an event handler (see <see cref="SamplePluginExtensions"/>), a navigation entry and an admin page.</summary>
public sealed class SamplePlugin : IForgePlugin
{
    public string Name => "sample";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddDirective<SampleStamp, SampleStampComponent>("sample-stamp")
            .UseTemplate<SampleBanner, SampleBannerComponent>()
            .AddHeadContribution<SampleHead>()
            .AddContentSecurityPolicySource(
                ForgeContentSecurityPolicyDirective.FrameSource,
                "https://sample.example.org"
            )
            .AddAdminPages<SamplePlugin>()
            .AddAdminNavigationItem("Sample <i>plugin</i>", "/plugins/sample/overview")
            .AddAdminNavigationItem("Sample restricted", "/plugins/sample/restricted", CmsRight.ManageSettings);
    }
}
