namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Writes new items to the store.</summary>
internal sealed class StoreImportSink(IContentStore store, IProgress<ImportProgress>? progress)
    : ImportSink(store, progress)
{
    protected override bool DryRun => false;

    protected override async ValueTask SaveAsync(ContentItem item, CancellationToken ct) =>
        _ = await Store.SaveAsync(item with { Version = null }, null, ct).ConfigureAwait(false);
}
