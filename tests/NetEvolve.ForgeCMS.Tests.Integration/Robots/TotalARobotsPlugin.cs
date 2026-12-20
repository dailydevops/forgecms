namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class TotalARobotsPlugin() : RobotsTestPlugin("total-a")
{
    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin.AddRobotsGroup("a", [.. Enumerable.Range(0, 50).Select(i => Disallow($"/a{i}"))]);
}
