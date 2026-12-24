namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Plugins;

public sealed class LivePlugin : IForgePlugin
{
    public string Name => "live";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDirective<LiveSlot, LiveComponent>("live-data");
    }
}
