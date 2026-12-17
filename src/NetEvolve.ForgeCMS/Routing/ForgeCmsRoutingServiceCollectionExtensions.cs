namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

internal static class ForgeCmsRoutingServiceCollectionExtensions
{
    // Also registers the rendering and caching services this feature owns.
    internal static IServiceCollection AddForgeRouting(this IServiceCollection services)
    {
        services.TryAddSingleton<ReservedPathPolicy>();
        services.TryAddSingleton(sp => sp.GetRequiredService<ReservedPathPolicy>().Set);
        services.TryAddScoped<RouteResolver>();
        services.TryAddScoped<ForgeCmsEndpoint>();
        return services.AddForgeRendering().AddForgeCaching();
    }
}
