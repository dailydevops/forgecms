namespace ForgePluginProject;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The plugin: it adds the <c>greeting</c> directive, for example <c>::greeting{name="Ada"}</c> on a page.</summary>
public sealed class GreetingPlugin : IForgePlugin
{
    /// <inheritdoc />
    public string Name => "forge-plugin-name";

    /// <inheritdoc />
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDirective<GreetingDirective, DefaultGreeting>("greeting");
    }
}
