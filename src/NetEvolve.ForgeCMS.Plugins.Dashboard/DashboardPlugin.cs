namespace NetEvolve.ForgeCMS.Plugins.Dashboard;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The dashboard plugin: one admin page with figures, for users who may see diagnostics.</summary>
public sealed class DashboardPlugin : IForgePlugin
{
    /// <summary>The address of the page below the admin prefix.</summary>
    internal const string PagePath = "/plugins/dashboard";

    /// <inheritdoc/>
    public string Name => "dashboard";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddAdminPages<DashboardPlugin>()
            .AddAdminNavigationItem("Dashboard", PagePath, CmsRight.ViewDiagnostics, 100);
    }
}
