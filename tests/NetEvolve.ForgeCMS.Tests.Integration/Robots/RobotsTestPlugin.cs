namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

// Synthetic plugins that only contribute robots rules; the names decide the merge order.
internal abstract class RobotsTestPlugin(string name) : IForgePlugin
{
    public string Name => name;

    public abstract void Configure(IForgePluginBuilder plugin);

    protected static RobotsRule Disallow(string path) => new(RobotsRuleKind.Disallow, path);

    protected static RobotsRule Allow(string path) => new(RobotsRuleKind.Allow, path);
}
