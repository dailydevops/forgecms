namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Runs the registered importers. It never overwrites an existing item and writes nothing in a dry run.</summary>
public interface IImportService
{
    /// <summary>The largest upload the import wizard accepts unless the host configures another value: 20 MiB.</summary>
    const long DefaultMaxUploadBytes = 20L * 1024 * 1024;

    /// <summary>Gets the largest file in bytes a caller that takes an upload (the import wizard) accepts.</summary>
    long MaxUploadBytes => DefaultMaxUploadBytes;

    /// <summary>Gets the registered importers; empty when none is registered.</summary>
    /// <returns>The importers.</returns>
    IReadOnlyList<IContentImporter> GetImporters();

    /// <summary>Runs one importer.</summary>
    /// <param name="importerId">The <see cref="IContentImporter.Id"/>.</param>
    /// <param name="source">The content of the source file.</param>
    /// <param name="sourceName">The client file name; checked against the extensions of the importer and used for messages only.</param>
    /// <param name="options">The options; at most 20 entries, keys of letters, digits, dot, hyphen and underscore up to 64 characters, values up to 256 characters without control characters.</param>
    /// <param name="dryRun">When <see langword="true"/>, nothing is written; the report states what would happen.</param>
    /// <param name="progress">Receives one report per item, or <see langword="null"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ImportRejectedException">The importer is unknown, the extension is not allowed or an option is not valid.</exception>
    ValueTask<ImportReport> RunAsync(
        string importerId,
        Stream source,
        string sourceName,
        IReadOnlyDictionary<string, string>? options,
        bool dryRun,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    );
}
