namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>The outcome of a content or asset copy.</summary>
/// <param name="DryRun">Whether the copy only planned the work and wrote nothing.</param>
/// <param name="SourceCount">The number of items found in the source.</param>
/// <param name="Copied">The number of items written to the target, or that would be written in a dry run.</param>
/// <param name="Skipped">The number of items that already exist in the target with an identical hash.</param>
/// <param name="TargetCount">The number of items in the target after the copy, for the scope of the copy.</param>
/// <param name="Mismatches">
/// The paths whose target item exists with a different hash or differs after the copy, and the paths that are invalid
/// or could not be copied, plus <c>(count)</c> when the target otherwise holds fewer items than the source.
/// </param>
public sealed record MigrationReport(
    bool DryRun,
    int SourceCount,
    int Copied,
    int Skipped,
    int TargetCount,
    IReadOnlyList<string> Mismatches
)
{
    /// <summary>Gets a value indicating whether every source item is, or in a dry run would be, in the target unchanged.</summary>
    public bool Verified => Mismatches.Count == 0;
}
