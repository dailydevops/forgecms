namespace NetEvolve.ForgeCMS.Plugins.Geo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Builds the <see cref="LlmsModel"/> from the route index: published items only, default language, collection by collection.</summary>
internal static class LlmsModelFactory
{
    private const int PageSize = CollectionDefinition.MaxPageSize;

    internal static async ValueTask<LlmsModel> CreateAsync(IServiceProvider services, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var site = services.GetRequiredService<ISiteConfigurationProvider>().Current;
        var index = services.GetRequiredService<IContentRouteIndex>();
        var store = services.GetRequiredService<IContentStore>();
        var options = services.GetRequiredService<GeoOptions>();
        var remaining = options.MaxItems;
        List<LlmsSection> sections = [];

        // The order of the configuration, then the order of the index: the same input gives the same document.
        foreach (var collection in site.Collections)
        {
            List<LlmsLink> links = [];
            for (var page = 1; remaining > 0; page++)
            {
                ct.ThrowIfCancellationRequested();
                var listed = await index
                    .GetListedItemsAsync(collection.Name, null, null, page, PageSize, ct)
                    .ConfigureAwait(false);
                foreach (var path in listed.Paths)
                {
                    if (remaining == 0)
                    {
                        break;
                    }

                    var address = await index.GetAddressAsync(path, ct).ConfigureAwait(false);
                    if (address is not { IsDraft: false })
                    {
                        continue;
                    }

                    var item = await store.GetAsync(path, ct).ConfigureAwait(false);
                    if (item is null or { Draft: true })
                    {
                        continue;
                    }

                    links.Add(new LlmsLink(item.Title, new Uri(Absolute(site, address.Address))));
                    remaining--;
                }

                if (page * PageSize >= listed.TotalCount)
                {
                    break;
                }
            }

            if (links.Count > 0)
            {
                sections.Add(new LlmsSection(collection.Name, links));
            }
        }

        return new LlmsModel(site.Title, options.Description, sections);
    }

    // The base address (host and optional base path) followed by the percent-encoded address; never built from the request.
    internal static string Absolute(SiteConfiguration site, string address)
    {
        var baseUrl = site.BaseUrl;
        var encoded = string.Join('/', address.Split('/').Select(Uri.EscapeDataString));
        return baseUrl.GetLeftPart(UriPartial.Authority) + baseUrl.AbsolutePath.TrimEnd('/') + encoded;
    }
}
