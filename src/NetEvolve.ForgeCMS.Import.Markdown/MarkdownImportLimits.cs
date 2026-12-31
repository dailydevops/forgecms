namespace NetEvolve.ForgeCMS.Import.Markdown;

/// <summary>The caps that protect the import from a hostile archive (zip bomb).</summary>
/// <param name="MaxEntries">The most entries the archive may hold; more rejects the whole import.</param>
/// <param name="MaxTotalBytes">The most uncompressed bytes all entries may add up to, as declared and as read; more rejects the import.</param>
/// <param name="MaxEntryBytes">The most uncompressed bytes one Markdown file may have; a larger file fails on its own.</param>
internal sealed record MarkdownImportLimits(
    int MaxEntries = 5_000,
    long MaxTotalBytes = 100L * 1024 * 1024,
    long MaxEntryBytes = 5L * 1024 * 1024
);
