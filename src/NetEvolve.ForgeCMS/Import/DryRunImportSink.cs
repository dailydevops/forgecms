namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>Records only. It does not override <c>SaveAsync</c>, so a dry run cannot change the store.</summary>
internal sealed class DryRunImportSink(
    IContentStore store,
    IAssetStore? assets,
    IProgress<ImportProgress>? progress,
    UploadValidator validator
) : ImportSink(store, assets, progress, validator)
{
    protected override bool DryRun => true;
}
