namespace NetEvolve.ForgeCMS.Migration;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Messaging;

internal sealed class MigrationService(MigrationStoreRegistry registry, IServiceProvider services) : IMigrationService
{
    public IReadOnlyList<MigrationStoreDescriptor> GetStores() => registry.Descriptors;

    public ValueTask<MigrationReport> MigrateContentAsync(
        string source,
        string target,
        IReadOnlyCollection<string>? collections = null,
        MigrationOptions? options = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var (from, to) = Resolve<IContentStore>(source, target, MigrationStoreKind.Content);
        options ??= new MigrationOptions();
        if (collections is null)
        {
            var site = services.GetService<ISiteConfigurationProvider>()
                ?? throw new InvalidOperationException(
                    "No site configuration is registered, so the collections cannot be derived; pass them explicitly."
                );
            collections = [.. site.Current.Collections.Select(c => c.Name)];
        }

        // Published for every target, because a second instance of the active store cannot be told apart. For another
        // store the page handlers only drop caches, but the audit log gets its entries. A dry run publishes nothing.
        var changes = new ChangeBatch(services);
        var tracked = changes.Track(to);
        var check = new ContentCheck(
            services.GetService<ContentTypeRegistry>(),
            services.GetService<ISiteConfigurationProvider>()
        );
        return changes.RunAsync(
            () =>
                ContentMigrator.CopyAsync(
                    from,
                    tracked,
                    collections,
                    options.DryRun,
                    check.Problem,
                    options.Progress,
                    ct
                ),
            ct
        );
    }

    public ValueTask<MigrationReport> MigrateAssetsAsync(
        string source,
        string target,
        MigrationOptions? options = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var (from, to) = Resolve<IAssetStore>(source, target, MigrationStoreKind.Assets);
        options ??= new MigrationOptions();
        var changes = new ChangeBatch(services);
        var tracked = changes.Track(to);
        return changes.RunAsync(() => AssetMigrator.CopyAsync(from, tracked, options.DryRun, ct, options.Progress), ct);
    }

    private (T Source, T Target) Resolve<T>(string source, string target, MigrationStoreKind kind)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        if (string.Equals(source, target, StringComparison.Ordinal))
        {
            throw new ArgumentException("Source and target must be different stores.", nameof(target));
        }

        var from = registry.Resolve<T>(source, kind, nameof(source));
        var to = registry.Resolve<T>(target, kind, nameof(target));
        return ReferenceEquals(from, to)
            ? throw new ArgumentException("Source and target resolve to the same store.", nameof(target))
            : (from, to);
    }
}
