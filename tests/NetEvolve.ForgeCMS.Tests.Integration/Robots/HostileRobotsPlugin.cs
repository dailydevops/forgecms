namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal sealed class HostileRobotsPlugin() : RobotsTestPlugin("hostile")
{
    internal const int Invalid = 15;

    public override void Configure(IForgePluginBuilder plugin) =>
        _ = plugin
            .AddRobotsGroup(
                "hostile-bot",
                [
                    Disallow("/a\r\nDisallow: /"),
                    Disallow("/a#b"),
                    Disallow("/a\0b"),
                    Disallow("/\u00e9"),
                    Disallow(""),
                    Disallow("x"),
                    Disallow("/" + new string('a', 200)),
                    Disallow(null!),
                    new RobotsRule((RobotsRuleKind)9, "/k"),
                    Disallow("/a b"),
                    Disallow("*"),
                    Allow("/ok"),
                    Disallow("/*.pdf$"),
                    Disallow("/q?a=1&b=<2>"),
                    Disallow("/" + new string('b', 199)),
                ]
            )
            .AddRobotsGroup("bad agent", [Disallow("/x")])
            .AddRobotsGroup("bot\r\nUser-agent: *", [Disallow("/x")])
            .AddRobotsGroup("", [Disallow("/x")])
            .AddRobotsGroup(new string('a', 65), [Disallow("/x")])
            .AddRobotsGroup("b\u00f6t", [Disallow("/x")]);
}
