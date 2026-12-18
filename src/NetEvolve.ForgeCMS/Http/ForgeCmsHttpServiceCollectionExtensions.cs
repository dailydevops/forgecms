namespace NetEvolve.ForgeCMS.Http;

using System.IO.Compression;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

internal static class ForgeCmsHttpServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeHttp(this IServiceCollection services)
    {
        _ = services.AddResponseCompression(o =>
        {
            o.EnableForHttps = true;
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
            o.MimeTypes =
            [
                "text/html",
                "text/css",
                "text/javascript",
                "application/javascript",
                "application/xml",
                "application/atom+xml",
                "application/rss+xml",
                "text/plain",
                "text/xml",
                "image/svg+xml",
            ];
        });
        _ = services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        _ = services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        _ = services.Replace(
            ServiceDescriptor.Singleton<IResponseCompressionProvider>(sp => new ForgeCmsCompressionProvider(
                new ResponseCompressionProvider(sp, sp.GetRequiredService<IOptions<ResponseCompressionOptions>>())
            ))
        );

        // Read lazily at the first render, after the host mapped its endpoints. A host without MapStaticAssets gets an empty map: no fingerprints.
        services.TryAddSingleton(sp => StaticAssetMap.From(sp.GetService<EndpointDataSource>()?.Endpoints ?? []));
        return services;
    }
}
