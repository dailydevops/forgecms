namespace NetEvolve.ForgeCMS.Uploads;

/// <summary>Options of the upload check (<c>ForgeCmsOptions.Uploads</c>). Both values are validated when the host starts.</summary>
public sealed class UploadOptions
{
    /// <summary>The largest accepted <see cref="MaxBytes"/>: 100 MB.</summary>
    public const long MaxBytesLimit = 100L * 1024 * 1024;

    /// <summary>The largest accepted <see cref="ScannerTimeout"/>: 5 minutes.</summary>
    public static readonly TimeSpan ScannerTimeoutLimit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the largest accepted upload in bytes. The default is 10 MB; allowed are 1 to <see cref="MaxBytesLimit"/>.
    /// The content is read into memory only up to this limit plus one byte. The core does not know the limit of the asset
    /// store (for the flat-file store <c>FlatFileOptions.MaxAssetBytes</c>) and cannot compare them; keep this value
    /// at or below the store limit.
    /// </summary>
    public long MaxBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>
    /// Gets or sets how long one <c>IUploadScanner</c> may take. The default is 30 seconds; allowed is more than zero up to
    /// <see cref="ScannerTimeoutLimit"/>.
    /// </summary>
    public TimeSpan ScannerTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
