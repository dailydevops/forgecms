namespace NetEvolve.ForgeCMS.Plugins.GitHub;

/// <summary>The outcome of one fetch: the figures, or <see langword="null"/> and a fixed reason key (never text of the foreign answer).</summary>
internal sealed record GitHubFetchResult(GitHubFigures? Figures, string Reason);
