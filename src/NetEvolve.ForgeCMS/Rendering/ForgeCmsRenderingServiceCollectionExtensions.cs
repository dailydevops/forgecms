namespace NetEvolve.ForgeCMS.Rendering;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsRenderingServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeRendering(this IServiceCollection services)
    {
        // Scoped: the page models read the stores, which a host may register as scoped.
        services.TryAddScoped<PageModelBuilder>();
        services.TryAddScoped<IPageRenderer, PageRenderer>();
        return services;
    }
}
