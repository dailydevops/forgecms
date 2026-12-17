namespace NetEvolve.ForgeCMS.FlatFile.Watching;

/// <summary>What the watcher knows about one file: size and modification time decide whether it is hashed again.</summary>
/// <param name="Length">The size in bytes.</param>
/// <param name="ModifiedTicks">The UTC modification time in ticks.</param>
/// <param name="Hash">The lowercase hexadecimal SHA-256 of the bytes, the same value the asset store reports as version.</param>
internal readonly record struct AssetFileState(long Length, long ModifiedTicks, string Hash);
