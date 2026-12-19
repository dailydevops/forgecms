namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The NuGet plugin: contributes the <c>nuget</c> directive. Added with <c>AddNuGet(...)</c>.</summary>
public sealed class NuGetPlugin : IForgePlugin
{
    /// <inheritdoc/>
    public string Name => "nuget";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDirective<NuGetDirective, NuGetComponent>("nuget");
    }
}
