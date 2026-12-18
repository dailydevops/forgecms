namespace NetEvolve.ForgeCMS.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

internal static class ForgePluginSet
{
    /// <summary>The plugins in the order they apply: by name (ordinal), independent of the order of the calls.</summary>
    internal static IReadOnlyList<ForgePluginRegistration> Ordered(IEnumerable<ForgePluginRegistration> plugins) =>
        [
            .. plugins
                .OrderBy(static p => p.Name, StringComparer.Ordinal)
                .ThenBy(static p => p.PluginType.FullName, StringComparer.Ordinal),
        ];
}
