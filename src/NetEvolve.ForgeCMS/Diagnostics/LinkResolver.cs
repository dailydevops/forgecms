namespace NetEvolve.ForgeCMS.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Decides whether an internal target resolves to a page, a file of a page or a global asset; keeps a bounded cache. Only looks up; nothing is requested.</summary>
internal sealed class LinkResolver(IContentRouteIndex index, IAssetStore? assets, ReservedPathPolicy? reserved)
{
    private const string MediaPrefix = "/media/";
    private readonly Dictionary<string, bool> _cache = new(StringComparer.Ordinal);

    internal IContentRouteIndex Index { get; } = index;

    internal async ValueTask<bool> ExistsAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_cache.TryGetValue(path, out var known))
        {
            return known;
        }

        var exists = await ResolveAsync(path, ct).ConfigureAwait(false);
        if (_cache.Count < ContentLinkChecker.MaxCachedTargets)
        {
            _cache[path] = exists;
        }

        return exists;
    }

    private async ValueTask<bool> ResolveAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var media = path.StartsWith(MediaPrefix, StringComparison.OrdinalIgnoreCase);
        // Platform paths (_framework, _content, host prefixes) are served by something else; they are not checked.
        if (!media && reserved?.IsReserved(path) == true)
        {
            return true;
        }

        if (await Index.ResolveAsync(path, ct).ConfigureAwait(false) is not RouteNotFound)
        {
            return true;
        }

        return media
            && assets is not null
            && AssetPath.TryCreate(path[1..], out var asset)
            && await assets.GetAsync(asset, ct).ConfigureAwait(false) is not null;
    }
}
