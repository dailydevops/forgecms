namespace NetEvolve.ForgeCMS.Admin.Migration;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal static class ForgeCmsAdminMigrationServiceCollectionExtensions
{
    // The audit entry of a real run carries its time.
    internal static IServiceCollection AddForgeAdminMigration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
