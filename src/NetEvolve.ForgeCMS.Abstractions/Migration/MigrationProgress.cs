namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>Reported once per source item while a migration runs.</summary>
/// <param name="Processed">The number of source items reached so far, including the one at <paramref name="Path"/>.</param>
/// <param name="Total">The number of source items when known, otherwise <see langword="null"/>.</param>
/// <param name="Path">The path of the item.</param>
public sealed record MigrationProgress(int Processed, int? Total, string Path);
