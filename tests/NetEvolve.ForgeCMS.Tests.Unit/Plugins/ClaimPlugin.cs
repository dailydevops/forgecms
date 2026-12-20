namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class ClaimPlugin : IForgePlugin
{
    public string Name => "claim";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDiagnosticTexts<ClaimPlugin>(new ForgePluginDiagnosticCode("ClaimantShared", "name"));
    }
}
