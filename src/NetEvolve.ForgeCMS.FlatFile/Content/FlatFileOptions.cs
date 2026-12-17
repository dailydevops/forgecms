namespace NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>Options of the flat-file stores. Bound from the <c>ForgeCms</c> configuration section.</summary>
public sealed class FlatFileOptions
{
    /// <summary>Gets or sets the content root. Relative paths are resolved against the application content root; absolute paths may lie outside the project.</summary>
    public string ContentRoot { get; set; } = "content";

    /// <summary>Gets or sets a value indicating whether file changes are watched (used by the watcher package of the work package WP-112).</summary>
    public bool WatchForChanges { get; set; } = true;

    /// <summary>Gets or sets the time bursts of file events are collapsed into one change.</summary>
    public TimeSpan WatchDebounce { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Gets or sets the maximum number of files read in parallel while the index is built.</summary>
    public int MaxDegreeOfParallelism { get; set; } = Environment.ProcessorCount;

    /// <summary>Gets or sets the maximum size in bytes of one asset written through the asset store. The default is 10 MB.</summary>
    public long MaxAssetBytes { get; set; } = 10 * 1024 * 1024;
}
