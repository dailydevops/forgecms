namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Records only. It does not override <c>SaveAsync</c>, so a dry run cannot change the store.</summary>
internal sealed class DryRunImportSink(
    IContentStore store,
    IAssetStore? assets,
    IProgress<ImportProgress>? progress,
    IUploadLimits? limits
) : ImportSink(store, assets, progress, limits)
{
    protected override bool DryRun => true;
}
