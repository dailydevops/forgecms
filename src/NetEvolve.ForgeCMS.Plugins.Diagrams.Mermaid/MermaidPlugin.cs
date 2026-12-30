namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The Mermaid plugin: one head contribution that adds the same-origin loader script.</summary>
public sealed class MermaidPlugin : IForgePlugin
{
    /// <inheritdoc/>
    public string Name => "mermaid";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddHeadContribution<MermaidHead>();
    }
}
