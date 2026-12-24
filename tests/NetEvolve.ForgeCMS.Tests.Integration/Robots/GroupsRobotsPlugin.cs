namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class GroupsRobotsPlugin() : RobotsTestPlugin("groups")
{
    public override void Configure(IForgePluginBuilder plugin)
    {
        for (var i = 1; i <= 21; i++)
        {
            _ = plugin.AddRobotsGroup($"bot{i}", [Disallow($"/g{i}")]);
        }
    }
}
