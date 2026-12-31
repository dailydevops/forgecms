namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Options of the import framework (<c>ForgeCmsOptions.Import</c>), validated when the host starts.</summary>
public sealed class ImportOptions
{
    /// <summary>The largest accepted <see cref="MaxUploadBytes"/>: 100 MiB, as the wizard holds the upload in memory.</summary>
    public const long MaxUploadBytesLimit = 100L * 1024 * 1024;

    /// <summary>
    /// Gets or sets the largest file in bytes the import wizard accepts. The default is 20 MiB; allowed are 1 to
    /// <see cref="MaxUploadBytesLimit"/>. An importer may have a lower limit of its own.
    /// </summary>
    public long MaxUploadBytes { get; set; } = IImportService.DefaultMaxUploadBytes;
}
