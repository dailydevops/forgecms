namespace NetEvolve.ForgeCMS.Admin.Crop;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAdminCropServiceCollectionExtensions
{
    // Scoped: the workflow asks the scoped authorizer and actor service of the circuit.
    internal static IServiceCollection AddForgeAdminCrop(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services.AddScoped<CropWorkflow>();
    }
}
