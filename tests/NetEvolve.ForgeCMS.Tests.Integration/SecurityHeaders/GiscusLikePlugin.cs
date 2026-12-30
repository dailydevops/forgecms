namespace NetEvolve.ForgeCMS.Tests.Integration.SecurityHeaders;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class GiscusLikePlugin : IForgePlugin
{
    public string Name => "giscus-like";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.ScriptSource, "https://giscus.app")
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.FrameSource, "https://giscus.app");
    }
}
