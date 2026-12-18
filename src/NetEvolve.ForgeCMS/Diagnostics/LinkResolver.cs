namespace NetEvolve.ForgeCMS.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Decides whether an internal target resolves to a page, a file of a page or a global asset; keeps a bounded cache. Only looks up; nothing is requested.</summary>
internal sealed class LinkResolver(IContentRouteIndex index, IAssetStore? assets, ReservedPathPolicy? reserved)
{
    private const string MediaPrefix = "/media/";
    private readonly Dictionary<string, Resolved> _cache = new(StringComparer.Ordinal);

    internal IContentRouteIndex Index { get; } = index;

    /// <summary>The outcome of one target: whether it resolves, and the file when it resolves to an asset-store file or a page-local file.</summary>
    internal readonly record struct Resolved(bool Exists, AssetPath Asset = default);

    internal async ValueTask<Resolved> ResolveTargetAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_cache.TryGetValue(path, out var known))
        {
            return known;
        }

        var resolved = await ResolveAsync(path, ct).ConfigureAwait(false);
        if (_cache.Count < ContentLinkChecker.MaxCachedTargets)
        {
            _cache[path] = resolved;
        }

        return resolved;
    }

    private async ValueTask<Resolved> ResolveAsync(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var media = path.StartsWith(MediaPrefix, StringComparison.OrdinalIgnoreCase);
        // Platform paths (_framework, _content, host prefixes) are served by something else; they are not checked.
        if (!media && reserved?.IsReserved(path) == true)
        {
            return new(true);
        }

        // Only a file is an asset; an alias or a moved address resolves to a redirect and counts as no usage (a documented limit).
        var route = await Index.ResolveAsync(path, ct).ConfigureAwait(false);
        if (route is not RouteNotFound)
        {
            return route is PageAssetRoute file ? new(true, file.Path) : new(true);
        }

        return
            media
            && assets is not null
            && AssetPath.TryCreate(path[1..], out var asset)
            && await assets.GetAsync(asset, ct).ConfigureAwait(false) is not null
            ? new(true, asset)
            : new(false);
    }
}
