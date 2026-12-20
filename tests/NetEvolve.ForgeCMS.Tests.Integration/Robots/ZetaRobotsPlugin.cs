namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class ZetaRobotsPlugin() : RobotsTestPlugin("zeta")
{
    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin
            .AddRobotsGroup("Googlebot", [Disallow("/private/"), Allow("/private/public/")])
            .AddRobotsGroup("*", [Disallow("/scratch/")]);
}
