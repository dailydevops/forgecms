namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Write side of the content diagnostics: stores, the core and plugins report through it. Every call replaces what
/// the same <c>owner</c> reported before, so a problem disappears when its reporter stops reporting it. Implementations
/// never throw into the caller.
/// </summary>
/// <remarks>
/// <c>owner</c> is a short, stable name of the reporter (for example <c>flatfile.content</c>). Entries of different
/// owners never replace each other. A store works without a registered sink and keeps logging.
/// </remarks>
public interface IContentDiagnosticsSink
{
    /// <summary>
    /// Replaces the entries of one owner for one source path, for example when a file is read again; an empty
    /// collection removes them (the file was fixed or deleted).
    /// </summary>
    /// <param name="owner">The name of the reporter.</param>
    /// <param name="sourcePath">The source path; <see cref="ContentDiagnosticEntry.SourcePath"/> of the entries is set to it.</param>
    /// <param name="entries">The new entries.</param>
    void ReplaceForSource(string owner, string sourcePath, IReadOnlyCollection<ContentDiagnosticEntry> entries);

    /// <summary>
    /// Replaces all entries of one owner at once, for example after an index rebuild; readers see either the old or the
    /// new set.
    /// </summary>
    /// <param name="owner">The name of the reporter.</param>
    /// <param name="entries">The new entries; the collector keeps no more than its limits.</param>
    /// <param name="droppedByReporter">The number of entries the reporter left out itself because of the limits.</param>
    void ReplaceAll(string owner, IReadOnlyCollection<ContentDiagnosticEntry> entries, int droppedByReporter = 0);

    /// <summary>
    /// Tells the collector that an index (content, routes, assets) was rebuilt and its reports are in. The collector
    /// then runs the link check over all pages; calls that come close together are coalesced into one pass.
    /// </summary>
    void NotifyIndexRebuilt();
}
