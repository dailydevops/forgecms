namespace NetEvolve.ForgeCMS.Assets.AzureBlob;

using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using Npgsql;

/// <summary>Registration of the Azure Blob asset store on the ForgeCMS builder.</summary>
public static class AzureBlobBuilderExtensions
{
    /// <summary>The name under which the Azure Blob asset store is registered for migration.</summary>
    public const string MigrationStoreName = "azureblob";

    /// <summary>
    /// Registers <see cref="AzureBlobAssetStore"/> as a singleton (owned by the container) and as
    /// <see cref="IAssetStore"/>. It needs a registered <see cref="NpgsqlDataSource"/> for the metadata. The store is also
    /// registered for migration under <see cref="MigrationStoreName"/>; the factory resolves the singleton, so the container
    /// disposes what it created. The metadata table is not created here: call
    /// <see cref="AzureBlobAssetSchema.EnsureAsync"/> at startup.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="containerFactory">Creates the existing, authorized blob container.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddAzureBlobAssetStore(
        this IForgeCmsBuilder builder,
        Func<IServiceProvider, BlobContainerClient> containerFactory
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(containerFactory);

        var services = builder.Services;
        services.TryAddSingleton(sp => new AzureBlobAssetStore(
            containerFactory(sp),
            sp.GetRequiredService<NpgsqlDataSource>(),
            sp.GetService<ILogger<AzureBlobAssetStore>>()
        ));
        services.TryAddSingleton<IAssetStore>(sp => sp.GetRequiredService<AzureBlobAssetStore>());
        if (!HasMigrationStore(services))
        {
            _ = builder.AddMigrationAssetStore(
                MigrationStoreName,
                sp => sp.GetRequiredService<AzureBlobAssetStore>(),
                "Azure Blob Storage with PostgreSQL metadata"
            );
        }

        return builder;
    }

    private static bool HasMigrationStore(IServiceCollection services) =>
        services.Any(d =>
            d.ServiceType == typeof(MigrationStoreRegistration)
            && d.ImplementationInstance is MigrationStoreRegistration r
            && r.Descriptor.Kind == MigrationStoreKind.Assets
            && r.Descriptor.Name == MigrationStoreName
        );
}
