namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

public sealed class ClaimantPlugin : IForgePlugin
{
    public string Name => "claimant";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDiagnosticTexts<ClaimantPlugin>(new ForgePluginDiagnosticCode("ClaimantShared", "name"));
    }
}
