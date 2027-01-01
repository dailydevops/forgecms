namespace NetEvolve.ForgeCMS.Audit;

/// <summary>Options of the audit log (<c>ForgeCmsOptions.Audit</c>).</summary>
public sealed class AuditOptions
{
    /// <summary>The largest allowed <see cref="RetentionMonths"/>.</summary>
    public const int MaxRetentionMonths = 1200;

    /// <summary>
    /// Gets or sets the directory the audit file store writes to. The file store needs it: with that store the start fails
    /// when it is empty. It must not be, contain or lie inside the content root, the web root, the application directory,
    /// the static on demand directory or a directory of a store, and must not be or be reached through a symbolic link. It
    /// is reachable through no address. The default is <see langword="null"/>.
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// Gets or sets how many whole months before the current one the file store keeps. Older month files are deleted when
    /// the host starts and when a new month begins; nothing else is ever deleted. The default is <see langword="null"/>:
    /// nothing is deleted. The value must be from 1 to <see cref="MaxRetentionMonths"/>.
    /// </summary>
    public int? RetentionMonths { get; set; }
}
