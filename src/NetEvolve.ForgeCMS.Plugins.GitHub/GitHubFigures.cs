namespace NetEvolve.ForgeCMS.Plugins.GitHub;

/// <summary>The figures of one repository. <see cref="OpenIssues"/> counts issues and pull requests together, as the API does.</summary>
internal sealed record GitHubFigures(long Stars, long Forks, long OpenIssues, string? Language);
