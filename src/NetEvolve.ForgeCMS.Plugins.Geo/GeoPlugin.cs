namespace NetEvolve.ForgeCMS.Plugins.Geo;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The GEO plugin: <c>/llms.txt</c>, a head link and the <c>robots.txt</c> groups of AI crawlers.</summary>
public sealed class GeoPlugin : IForgePlugin
{
    /// <summary>The address of the document.</summary>
    internal const string Address = "/llms.txt";

    // Well-known crawlers of AI services; named in the docs, allowed by default.
    internal static readonly string[] KnownCrawlers =
    [
        "GPTBot",
        "ChatGPT-User",
        "ClaudeBot",
        "PerplexityBot",
        "Google-Extended",
    ];

    /// <inheritdoc/>
    public string Name => "geo";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var options = GeoExtensions.Current;
        _ = plugin.AddDocument<LlmsTemplate, DefaultLlmsTemplate, LlmsModel>(
            Address,
            ForgeDocumentContentType.Text,
            LlmsModelFactory.CreateAsync
        );
        if (options.HeadLink)
        {
            _ = plugin.AddHeadContribution<GeoHead>();
        }

        if (!options.Robots)
        {
            return;
        }

        var disallowed = new HashSet<string>(options.DisallowedCrawlers, StringComparer.OrdinalIgnoreCase);
        foreach (
            var crawler in KnownCrawlers.Concat(options.DisallowedCrawlers).Distinct(StringComparer.OrdinalIgnoreCase)
        )
        {
            var kind = disallowed.Contains(crawler) ? RobotsRuleKind.Disallow : RobotsRuleKind.Allow;
            _ = plugin.AddRobotsGroup(crawler, [new RobotsRule(kind, "/")]);
        }
    }
}
