namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class TotalBRobotsPlugin() : RobotsTestPlugin("total-b")
{
    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin.AddRobotsGroup("b", [.. Enumerable.Range(0, 50).Select(i => Disallow($"/b{i}"))]);
}
