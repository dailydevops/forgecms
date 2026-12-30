namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>
/// A store registered for migration. Infrastructure of <see cref="MigrationBuilderExtensions"/>; the core collects
/// these and implements <see cref="IMigrationService"/> on them.
/// </summary>
/// <param name="Descriptor">The description of the store.</param>
/// <param name="Factory">Creates the store (an <c>IContentStore</c> or an <c>IAssetStore</c>, by the kind of the descriptor); called at most once.</param>
public sealed record MigrationStoreRegistration(
    MigrationStoreDescriptor Descriptor,
    Func<IServiceProvider, object> Factory
);
