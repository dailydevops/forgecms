namespace NetEvolve.ForgeCMS.Preview;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsPreviewServiceCollectionExtensions
{
    internal static IServiceCollection AddForgePreview(this IServiceCollection services)
    {
        services.TryAddSingleton<PreviewGate>();
        return services;
    }
}
