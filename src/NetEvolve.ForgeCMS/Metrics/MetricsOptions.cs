namespace NetEvolve.ForgeCMS.Metrics;

/// <summary>Options of the page view counters (<c>ForgeCmsOptions.Metrics</c>).</summary>
public sealed class MetricsOptions
{
    /// <summary>The largest allowed <see cref="RetentionMonths"/>.</summary>
    public const int MaxRetentionMonths = 120;

    /// <summary>
    /// Gets or sets the directory the file store keeps the counters in (one JSON file per month). The default is
    /// <see langword="null"/>: the counters live in memory only and are lost on restart. A directory that is set but not
    /// allowed stops the start: it must not be, contain or lie inside the content root, the web root, the application
    /// directory, the static on demand directory, the audit directory or a directory of a store, and must not be or be
    /// reached through a symbolic link. Only one host process may use a directory; there is no lock file.
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// Gets or sets how many whole months before the current one the file store keeps. Older month files are deleted when
    /// the host starts and when a new month begins. The default is <see langword="null"/>: nothing is deleted. The value
    /// must be from 1 to <see cref="MaxRetentionMonths"/>; a wrong value stops the start, with or without a directory.
    /// </summary>
    public int? RetentionMonths { get; set; }
}
