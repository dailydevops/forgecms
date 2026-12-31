namespace NetEvolve.ForgeCMS.Settings;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Settings;

internal static class ForgeCmsSettingsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeSettings(this IServiceCollection services)
    {
        // The in-memory store is the default; a store the host registered, before or after, is the one that is used.
        services.TryAddSingleton<ISiteSettingsStore, InMemorySiteSettingsStore>();
        services.TryAddSingleton<SiteSettingsService>();
        services.TryAddSingleton<ISiteSettings>(sp => sp.GetRequiredService<SiteSettingsService>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(typeof(ISiteSettings<>), typeof(SiteSettingsAccessor<>));
        return services;
    }
}
