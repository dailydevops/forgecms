namespace NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>Writes files atomically: temp file in the same directory, then move with overwrite.</summary>
public static class AtomicFileWriter
{
    /// <summary>Writes a file atomically; a reader sees the old or the new content, never a partial file.</summary>
    /// <param name="fullPath">The absolute target path. Missing directories are created.</param>
    /// <param name="content">The content.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    public static async ValueTask WriteAsync(string fullPath, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);

        var directory = Path.GetDirectoryName(fullPath)!;
        _ = Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temp, content, ct).ConfigureAwait(false);
            File.Move(temp, fullPath, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
