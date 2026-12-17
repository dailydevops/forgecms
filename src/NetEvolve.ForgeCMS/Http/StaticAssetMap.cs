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
        foreach (var endpoint in endpoints)
        {
            var descriptor = endpoint.Metadata.GetMetadata<StaticAssetDescriptor>();
            if (descriptor is { Selectors.Count: 0 } && !string.IsNullOrEmpty(descriptor.Route))
            {
                assets.Add(
                    new ResourceAsset(
                        descriptor.Route,
                        [.. descriptor.Properties.Select(p => new ResourceAssetProperty(p.Name, p.Value))]
                    )
                );
            }
        }

        return new ResourceAssetCollection(assets);
    }
}
