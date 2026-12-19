namespace NetEvolve.ForgeCMS.Plugins.GitHub;

/// <summary>The allow-list the host gave at registration; the only names ever fetched.</summary>
internal sealed record GitHubOptions(IReadOnlyList<string> Repositories);
