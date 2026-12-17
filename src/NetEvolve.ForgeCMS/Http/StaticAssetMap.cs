namespace NetEvolve.ForgeCMS.Http;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.StaticAssets;

/// <summary>
/// Builds the platform's <see cref="ResourceAssetCollection"/> (label to fingerprinted route) from the descriptors that
/// <c>MapStaticAssets</c> attaches to its endpoints; no hashing of our own.
/// </summary>
internal static class StaticAssetMap
{
    internal static ResourceAssetCollection From(IEnumerable<Microsoft.AspNetCore.Http.Endpoint> endpoints)
    {
        var assets = new List<ResourceAsset>();
        // A host that maps the same manifest twice (MapStaticAssets plus MapForgeCmsAdmin) lists a route twice, and the
        // collection throws on a repeated label. The first descriptor wins; labels compare like the collection does
        // (case-insensitive), routes are URL paths (ordinal).
        var routes = new HashSet<string>(StringComparer.Ordinal);
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in endpoints)
        {
            var descriptor = endpoint.Metadata.GetMetadata<StaticAssetDescriptor>();
            if (descriptor is { Selectors.Count: 0 } && !string.IsNullOrEmpty(descriptor.Route))
            {
                var properties = descriptor
                    .Properties.Select(p => new ResourceAssetProperty(p.Name, p.Value))
                    .ToArray();
                var label = properties.FirstOrDefault(p => p.Name == "label")?.Value;
                if (routes.Add(descriptor.Route) && (label is null || labels.Add(label)))
                {
                    assets.Add(new ResourceAsset(descriptor.Route, properties));
                }
            }
        }

        return new ResourceAssetCollection(assets);
    }
}
