namespace NetEvolve.ForgeCMS.Admin.Assets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAdminAssetsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeAdminAssets(this IServiceCollection services)
    {
        // Scoped: it works with the actor and authorizer of the current circuit.
        services.TryAddScoped<AssetActions>();
        return services;
    }
}
