namespace NetEvolve.ForgeCMS.Admin.Crop;

using Microsoft.Extensions.DependencyInjection;

internal static class ForgeCmsAdminCropServiceCollectionExtensions
{
    // Scoped: the workflow asks the scoped authorizer and actor service of the circuit.
    internal static IServiceCollection AddForgeAdminCrop(this IServiceCollection services) =>
        services.AddScoped<CropWorkflow>();
}
