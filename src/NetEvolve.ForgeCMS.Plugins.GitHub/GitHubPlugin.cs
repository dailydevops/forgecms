namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>The GitHub plugin: the <c>github</c> directive shows the last known figures of a repository.</summary>
public sealed class GitHubPlugin : IForgePlugin
{
    /// <inheritdoc/>
    public string Name => "github";

    /// <inheritdoc/>
    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDirective<GitHubDirective, DefaultGitHub>("github");
        _ = plugin.AddDiagnosticTexts<GitHubDiagnosticResources>(
            new ForgePluginDiagnosticCode(GitHubDiagnostics.NotAllowed, "name"),
            new ForgePluginDiagnosticCode(GitHubDiagnostics.FetchFailed, "name")
        );
    }
}
