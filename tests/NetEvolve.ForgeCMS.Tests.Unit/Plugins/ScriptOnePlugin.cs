namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class ScriptOnePlugin : IForgePlugin
{
    public string Name => "script-one";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddContentSecurityPolicySource(
            ForgeContentSecurityPolicyDirective.ScriptSource,
            "https://giscus.app"
        );
    }
}
