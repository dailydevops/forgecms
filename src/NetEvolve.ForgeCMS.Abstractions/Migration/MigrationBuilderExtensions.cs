namespace NetEvolve.ForgeCMS.Abstractions.Migration;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registers stores for migration on the ForgeCMS builder.</summary>
public static class MigrationBuilderExtensions
{
    /// <summary>
    /// Registers a content store under a name. This does not replace the <see cref="IContentStore"/> of the site.
    /// Names are unique per kind; a duplicate fails the start.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="name">The name, see <see cref="MigrationStoreDescriptor"/>.</param>
    /// <param name="factory">Creates the store; called at most once. The store is not disposed by the container.</param>
    /// <param name="description">An optional short text for the operator.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddMigrationStore(
        this IForgeCmsBuilder builder,
        string name,
        Func<IServiceProvider, IContentStore> factory,
        string? description = null
    )
    {
        ArgumentNullException.ThrowIfNull(factory);
        return Add(builder, new MigrationStoreDescriptor(name, MigrationStoreKind.Content, description), factory);
    }

    /// <summary>
    /// Registers an asset store under a name. This does not replace the <see cref="IAssetStore"/> of the site.
    /// Names are unique per kind; a duplicate fails the start.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="name">The name, see <see cref="MigrationStoreDescriptor"/>.</param>
    /// <param name="factory">Creates the store; called at most once. The store is not disposed by the container.</param>
    /// <param name="description">An optional short text for the operator.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddMigrationAssetStore(
        this IForgeCmsBuilder builder,
        string name,
        Func<IServiceProvider, IAssetStore> factory,
        string? description = null
    )
    {
        ArgumentNullException.ThrowIfNull(factory);
        return Add(builder, new MigrationStoreDescriptor(name, MigrationStoreKind.Assets, description), factory);
    }

    private static IForgeCmsBuilder Add(
        IForgeCmsBuilder builder,
        MigrationStoreDescriptor descriptor,
        Func<IServiceProvider, object> factory
    )
    {
        ArgumentNullException.ThrowIfNull(builder);
        _ = builder.Services.AddSingleton(new MigrationStoreRegistration(descriptor, factory));
        return builder;
    }
}
