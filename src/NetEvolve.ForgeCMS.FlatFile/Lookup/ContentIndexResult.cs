namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>Result of <see cref="ContentIndexBuilder.Build"/>.</summary>
/// <param name="Entries">The route table, ordered by URL (ordinal).</param>
/// <param name="Warnings">The warnings for ignored files, ordered by path (ordinal).</param>
public sealed record ContentIndexResult(IReadOnlyList<LookupEntry> Entries, IReadOnlyList<LookupWarning> Warnings);
