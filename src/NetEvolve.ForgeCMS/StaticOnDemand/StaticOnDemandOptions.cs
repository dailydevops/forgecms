namespace NetEvolve.ForgeCMS.StaticOnDemand;

/// <summary>
/// Options of static on demand: rendered public pages are also stored as files below a directory and read back as a second
/// cache level below the page cache. It is off by default; see <c>docs/static-on-demand.md</c>.
/// </summary>
public sealed class StaticOnDemandOptions
{
    /// <summary>
    /// Gets or sets the target directory, or <see langword="null"/> (the default) to switch the feature off. The directory
    /// must be empty or carry the ForgeCMS marker file, must not be, contain or lie inside the content root, the web root
    /// (<c>wwwroot</c>), the application directory or a protected directory of a store, and neither it nor a parent may be a
    /// symbolic link; otherwise the host does not start. At start every file ForgeCMS wrote there before is deleted. The
    /// feature is off in the <c>Development</c> environment.
    /// </summary>
    public string? Directory { get; set; }

    internal int MaxFiles { get; set; } = 10_000;

    internal long MaxBytes { get; set; } = 256L * 1024 * 1024;
}
