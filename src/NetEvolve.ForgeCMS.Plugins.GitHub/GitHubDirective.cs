namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The slot of the <c>github</c> directive; a component that inherits it renders the directive.</summary>
public abstract class GitHubDirective : ForgeDirective<GitHubModel>;
