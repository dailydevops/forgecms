namespace NetEvolve.ForgeCMS.Abstractions.Import;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Where an importer puts what it reads. The framework supplies the sink: in a dry run it only records and writes nothing,
/// in a real run it writes through the content store. An importer therefore needs no dry-run branch of its own.
/// A sink never overwrites an item that exists.
/// </summary>
public interface IImportSink
{
    /// <summary>Hands one item over.</summary>
    /// <param name="item">The item; its version must be <see langword="null"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The recorded item with its outcome.</returns>
    ValueTask<ImportItem> WriteAsync(ContentItem item, CancellationToken ct);

    /// <summary>
    /// Hands one file over. It is written through the asset store, never overwrites an existing asset (that one is
    /// <see cref="ImportItemStatus.Skipped"/> with a warning) and, in a dry run, is only recorded.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The recorded item, named by the asset path, with its outcome.</returns>
    ValueTask<ImportItem> WriteAssetAsync(ImportAsset asset, CancellationToken ct);

    /// <summary>Records an item that could not be read from the source, as <see cref="ImportItemStatus.Failed"/> with an error problem.</summary>
    /// <param name="path">The path of the item, or its name in the source when no valid content path exists.</param>
    /// <param name="message">What is wrong; plain text without exception details.</param>
    void Fail(string path, string message);

    /// <summary>Records a problem that does not belong to a single item, or a warning for an item.</summary>
    /// <param name="problem">The problem.</param>
    void AddProblem(ImportProblem problem);

    /// <summary>Gets the report of everything recorded so far.</summary>
    /// <returns>The report.</returns>
    ImportReport CreateReport();
}
