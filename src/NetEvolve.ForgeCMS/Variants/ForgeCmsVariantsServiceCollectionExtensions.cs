namespace NetEvolve.ForgeCMS.Variants;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.Pulse.Extensibility;

internal static class ForgeCmsVariantsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeVariants(this IServiceCollection services)
    {
        services.TryAddSingleton<VariantQueue>();
        services.TryAddScoped<VariantService>();
        services.TryAddScoped<IVariantCatalog>(sp => sp.GetRequiredService<VariantService>());
        services.TryAddScoped<IVariantCropService>(sp => sp.GetRequiredService<VariantService>());
        services.TryAddScoped<IAssetCropService>(sp => sp.GetRequiredService<VariantService>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<AssetChanged>, VariantAssetHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, VariantWorker>());
        return services;
    }
}
