namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>
/// Copies content or assets between two stores that the operator registered under names. Items that exist in the
/// target with an equal hash are skipped; items that differ are reported and never overwritten, so a cancelled or
/// failed run can simply be started again.
/// </summary>
public interface IMigrationService
{
    /// <summary>Gets the registered stores. The list is empty when the operator registered none.</summary>
    /// <returns>The descriptors, content stores and asset stores, in registration order.</returns>
    IReadOnlyList<MigrationStoreDescriptor> GetStores();

    /// <summary>Copies the content of the store <paramref name="source"/> into the store <paramref name="target"/>.</summary>
    /// <param name="source">The name of the content store to read from.</param>
    /// <param name="target">The name of the content store to write to; it must differ from <paramref name="source"/>.</param>
    /// <param name="collections">
    /// The collections to copy; a store cannot list them. <see langword="null"/> means all collections of the
    /// configured site configuration (<c>ISiteConfigurationProvider</c>).
    /// </param>
    /// <param name="options">The options; <see langword="null"/> means a dry run without progress.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The report.</returns>
    /// <exception cref="UnknownMigrationStoreException">A name is not registered as a content store.</exception>
    /// <exception cref="ArgumentException">A name is empty or both names are equal.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="collections"/> is <see langword="null"/> and no site configuration is registered.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled; items copied so far stay in the target.</exception>
    ValueTask<MigrationReport> MigrateContentAsync(
        string source,
        string target,
        IReadOnlyCollection<string>? collections = null,
        MigrationOptions? options = null,
        CancellationToken ct = default
    );

    /// <summary>Copies the assets of the store <paramref name="source"/> into the store <paramref name="target"/>.</summary>
    /// <param name="source">The name of the asset store to read from.</param>
    /// <param name="target">The name of the asset store to write to; it must differ from <paramref name="source"/>.</param>
    /// <param name="options">The options; <see langword="null"/> means a dry run without progress.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The report.</returns>
    /// <exception cref="UnknownMigrationStoreException">A name is not registered as an asset store.</exception>
    /// <exception cref="ArgumentException">A name is empty or both names are equal.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled; assets copied so far stay in the target.</exception>
    ValueTask<MigrationReport> MigrateAssetsAsync(
        string source,
        string target,
        MigrationOptions? options = null,
        CancellationToken ct = default
    );
}
