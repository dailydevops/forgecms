namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class ManyRobotsPlugin() : RobotsTestPlugin("many")
{
    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin.AddRobotsGroup("*", [.. Enumerable.Range(0, 60).Select(i => Disallow($"/p{i}"))]);
}
