namespace NetEvolve.ForgeCMS.Localization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsLocalizationServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeLocalization(this IServiceCollection services)
    {
        services.TryAddScoped<LanguageFallback>();
        return services;
    }
}
