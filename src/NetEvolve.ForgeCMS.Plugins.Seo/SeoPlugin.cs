namespace NetEvolve.ForgeCMS.Plugins.Seo;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The SEO plugin: one head contribution and the <c>robots.txt</c> rules.</summary>
public sealed class SeoPlugin : IForgePlugin
{
    /// <inheritdoc/>
    public string Name => "seo";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var options = SeoExtensions.Current;
        _ = plugin.AddHeadContribution<SeoHead>();
        if (options.Robots)
        {
            _ = plugin.AddRobotsGroup(
                "*",
                [
                    new RobotsRule(RobotsRuleKind.Disallow, "/search"),
                    .. options.RobotsDisallow.Select(static p => new RobotsRule(RobotsRuleKind.Disallow, p)),
                ]
            );
        }
    }
}
