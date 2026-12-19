namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using System.Collections.Concurrent;

/// <summary>The last known figures, in memory only. The directive reads it and never fetches.</summary>
internal sealed class GitHubSnapshot
{
    private readonly ConcurrentDictionary<string, GitHubFigures> _figures = new(StringComparer.OrdinalIgnoreCase);

    internal GitHubFigures? Get(string repository) => _figures.GetValueOrDefault(repository);

    /// <summary>Stores the figures; returns whether they differ from what was known.</summary>
    internal bool Set(string repository, GitHubFigures figures)
    {
        var changed = true;
        _ = _figures.AddOrUpdate(repository, figures, (_, old) =>
        {
            changed = old != figures;
            return figures;
        });
        return changed;
    }
}
