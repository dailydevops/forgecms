namespace NetEvolve.ForgeCMS.DynamicSlots;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

internal static class ForgeCmsDynamicSlotsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeDynamicSlots(this IServiceCollection services)
    {
        _ = services.AddOptions<DynamicSlotOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<DynamicSlotOptions>, DynamicSlotValidator>();
        services.TryAddSingleton(sp => new DynamicSlotSet(sp.GetRequiredService<IOptions<DynamicSlotOptions>>().Value));
        // Scoped: it rebuilds page models, which read the stores.
        services.TryAddScoped<DynamicSlotFiller>();
        return services;
    }
}
