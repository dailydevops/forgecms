namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class AlphaRobotsPlugin() : RobotsTestPlugin("alpha")
{
    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin
            .AddRobotsGroup("googlebot", [Disallow("/alpha/"), Disallow("/private/")])
            .AddRobotsGroup("bingbot", [Disallow("/b/")])
            .AddRobotsGroup("emptybot", []);
}
