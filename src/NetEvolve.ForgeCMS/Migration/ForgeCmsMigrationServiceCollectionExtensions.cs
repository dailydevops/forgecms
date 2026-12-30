namespace NetEvolve.ForgeCMS.Migration;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Migration;

internal static class ForgeCmsMigrationServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeMigration(this IServiceCollection services)
    {
        // Always registered; without registered stores GetStores() is empty.
        services.TryAddSingleton<MigrationStoreRegistry>();
        services.TryAddSingleton<IMigrationService, MigrationService>();
        // Fails the start, not the first migration, when a name is registered twice for one kind.
        _ = services.AddOptions<MigrationRegistryOptions>().ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<MigrationRegistryOptions>, MigrationRegistryValidator>()
        );
        return services;
    }
}
