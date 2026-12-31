namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>The outcome of an import: every item and every problem, so a dry run shows exactly what a real run would do.</summary>
/// <param name="DryRun">Whether the import only planned the work and wrote nothing.</param>
/// <param name="Items">Every item of the source, in source order.</param>
/// <param name="Problems">Every problem, in the order it was found.</param>
public sealed record ImportReport(bool DryRun, IReadOnlyList<ImportItem> Items, IReadOnlyList<ImportProblem> Problems)
{
    /// <summary>Gets the number of items created, or in a dry run to be created.</summary>
    public int Created => Count(ImportItemStatus.Created);

    /// <summary>Gets the number of items updated, or in a dry run to be updated.</summary>
    public int Updated => Count(ImportItemStatus.Updated);

    /// <summary>Gets the number of items left as they are.</summary>
    public int Skipped => Count(ImportItemStatus.Skipped);

    /// <summary>Gets the number of items that failed.</summary>
    public int Failed => Count(ImportItemStatus.Failed);

    private int Count(ImportItemStatus status) => Items.Count(i => i.Status == status);
}
