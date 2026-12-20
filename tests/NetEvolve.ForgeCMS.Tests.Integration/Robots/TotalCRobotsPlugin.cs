namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class TotalCRobotsPlugin() : RobotsTestPlugin("total-c")
{
    public override void Configure(IForgePluginBuilder plugin) => _ = plugin.AddRobotsGroup("c", [Disallow("/c")]);
}
