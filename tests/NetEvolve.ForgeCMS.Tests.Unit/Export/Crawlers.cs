namespace NetEvolve.ForgeCMS.Tests.Unit.Export;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A plugin with robots rules, some of them invalid.</summary>
public sealed class Crawlers : IForgePlugin
{
    public string Name => "crawlers";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddRobotsGroup(
                "*",
                [
                    new RobotsRule(RobotsRuleKind.Disallow, "/drafts/"),
                    new RobotsRule(RobotsRuleKind.Allow, "/drafts/ok"),
                    new RobotsRule(RobotsRuleKind.Disallow, "no-slash"),
                    new RobotsRule(RobotsRuleKind.Disallow, "/a#b"),
                ]
            )
            .AddRobotsGroup("bad agent", [new RobotsRule(RobotsRuleKind.Disallow, "/")])
            .AddRobotsGroup("*", [new RobotsRule(RobotsRuleKind.Disallow, "/drafts/")]);
    }
}
