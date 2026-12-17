namespace NetEvolve.ForgeCMS.FlatFile.Watching;

using NetEvolve.ForgeCMS.Abstractions.Messaging;

/// <summary>One difference between two asset snapshots.</summary>
/// <param name="Path">The relative asset path.</param>
/// <param name="Kind">The kind of change.</param>
/// <param name="Version">The new version, or <see langword="null"/> for a deleted asset.</param>
internal sealed record AssetChange(string Path, ChangeKind Kind, string? Version);
