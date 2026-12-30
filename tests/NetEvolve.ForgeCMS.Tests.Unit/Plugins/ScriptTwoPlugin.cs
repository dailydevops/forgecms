namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class ScriptTwoPlugin : IForgePlugin
{
    public string Name => "script-two";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddContentSecurityPolicySource(
            ForgeContentSecurityPolicyDirective.ScriptSource,
            "https://GISCUS.app:443"
        );
    }
}
