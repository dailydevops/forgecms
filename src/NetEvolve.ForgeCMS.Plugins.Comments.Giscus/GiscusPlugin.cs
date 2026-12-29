namespace NetEvolve.ForgeCMS.Plugins.Comments.Giscus;

using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The giscus plugin: the <c>Comments</c> slot, its consent placeholder and the two allowed origins.</summary>
public sealed class GiscusPlugin : IForgePlugin
{
    internal const string Origin = "https://giscus.app";

    /// <inheritdoc/>
    public string Name => "giscus";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .UseTemplate<NetEvolve.ForgeCMS.Abstractions.Templates.Comments, GiscusComments>()
            .UseTemplate<ConsentPlaceholder, GiscusConsentPlaceholder>()
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.ScriptSource, Origin)
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.FrameSource, Origin);
    }
}
