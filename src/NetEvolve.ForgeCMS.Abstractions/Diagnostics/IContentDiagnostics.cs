namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Read-only view of the current content diagnostics. The data is internal: nothing here is served over HTTP.
/// </summary>
/// <remarks>
/// The collector holds at most 200 entries per source path and 5,000 in total; <see cref="DroppedCount"/> counts what
/// did not fit. All text is limited to 500 characters and free of control characters.
/// </remarks>
public interface IContentDiagnostics
{
    /// <summary>Gets the number of entries that were dropped because of the limits, in the current state.</summary>
    int DroppedCount { get; }

    /// <summary>Gets the current diagnostics, ordered by source path, code and line (ordinal).</summary>
    /// <param name="sourcePath">The source path to filter by (ordinal, exact), or <see langword="null"/> for all entries.</param>
    /// <returns>A snapshot; later changes do not affect it.</returns>
    IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null);
}
