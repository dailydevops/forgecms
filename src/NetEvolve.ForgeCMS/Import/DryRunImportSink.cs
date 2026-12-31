namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Records only. It does not override <c>SaveAsync</c>, so a dry run cannot change the store.</summary>
internal sealed class DryRunImportSink(IContentStore store, IProgress<ImportProgress>? progress)
    : ImportSink(store, progress)
{
    protected override bool DryRun => true;
}
