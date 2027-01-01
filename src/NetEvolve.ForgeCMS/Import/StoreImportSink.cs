namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>Writes new items to the store.</summary>
internal sealed class StoreImportSink(
    IContentStore store,
    IAssetStore? assets,
    IProgress<ImportProgress>? progress,
    UploadValidator validator,
    ContentCheck check
) : ImportSink(store, assets, progress, validator, check)
{
    protected override bool DryRun => false;

    protected override async ValueTask SaveAsync(ContentItem item, CancellationToken ct) =>
        _ = await Store.SaveAsync(item with { Version = null }, null, ct).ConfigureAwait(false);

    protected override async ValueTask SaveAssetAsync(IAssetStore assets, ImportAsset asset, CancellationToken ct) =>
        _ = await assets.SaveAsync(asset.Path, asset.Content, asset.ContentType, null, ct).ConfigureAwait(false);
}
