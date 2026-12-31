namespace NetEvolve.ForgeCMS.Admin.Import;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAdminImportServiceCollectionExtensions
{
    // The audit entry of a real run carries its time.
    internal static IServiceCollection AddForgeAdminImport(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
