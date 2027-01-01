namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Writes new items to the store.</summary>
internal sealed class StoreImportSink(
    IContentStore store,
    IAssetStore? assets,
    IProgress<ImportProgress>? progress,
    IUploadLimits? limits
) : ImportSink(store, assets, progress, limits)
{
    protected override bool DryRun => false;

    protected override async ValueTask SaveAsync(ContentItem item, CancellationToken ct) =>
        _ = await Store.SaveAsync(item with { Version = null }, null, ct).ConfigureAwait(false);

    protected override async ValueTask SaveAssetAsync(IAssetStore assets, ImportAsset asset, CancellationToken ct) =>
        _ = await assets.SaveAsync(asset.Path, asset.Content, asset.ContentType, null, ct).ConfigureAwait(false);
}
