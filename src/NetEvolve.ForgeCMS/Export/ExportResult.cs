namespace NetEvolve.ForgeCMS.Export;

/// <summary>The outcome of a static export. Entries are site addresses (or content paths), cleaned for display.</summary>
/// <param name="Exported">The addresses that were written.</param>
/// <param name="Skipped">The addresses that were not exported on purpose, for example invalid or unsupported ones.</param>
/// <param name="Failed">The addresses whose rendering or writing failed.</param>
public sealed record ExportResult(
    IReadOnlyList<string> Exported,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<string> Failed
);
