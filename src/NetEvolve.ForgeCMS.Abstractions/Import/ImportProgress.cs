namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Reported once per item while an import runs.</summary>
/// <param name="Processed">The number of items handled so far, including the one at <paramref name="Path"/>.</param>
/// <param name="Path">The content path of the item.</param>
public sealed record ImportProgress(int Processed, string Path);
