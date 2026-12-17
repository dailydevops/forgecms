namespace NetEvolve.ForgeCMS.Assets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAssetsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeAssets(this IServiceCollection services)
    {
        services.TryAddScoped<AssetDelivery>();
        return services;
    }
}
