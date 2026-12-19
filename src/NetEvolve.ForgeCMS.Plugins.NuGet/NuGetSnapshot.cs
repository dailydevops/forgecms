namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using System.Collections.Concurrent;

/// <summary>The last known figures, in memory only. Directives read it; only the fetcher writes it.</summary>
internal sealed class NuGetSnapshot
{
    private readonly ConcurrentDictionary<string, NuGetFigures> _figures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the figures of <paramref name="id"/>, or <see langword="null"/> when none are known.</summary>
    internal NuGetFigures? Get(string id) => _figures.GetValueOrDefault(id);

    /// <summary>Stores the figures and tells whether they differ from the known ones.</summary>
    internal bool Update(string id, NuGetFigures figures)
    {
        var changed = !figures.Equals(Get(id));
        _figures[id] = figures;
        return changed;
    }
}
