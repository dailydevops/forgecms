namespace NetEvolve.ForgeCMS.FlatFile.Watching;

/// <summary>
/// Stamps (size, modification time) of every Markdown file below the content root, taken before and after a
/// rebuild. A file that differs between the two stamps was still being written; a file that cannot be opened for
/// reading is unreadable. Symbolic links, hidden and system files are skipped.
/// </summary>
internal static class ContentStability
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
        IgnoreInaccessible = false,
    };

    /// <summary>Stamps all Markdown files; files that cannot be opened go to <paramref name="unreadable"/>.</summary>
    public static Dictionary<string, (long Length, long Ticks)> Capture(string root, ICollection<string> unreadable)
    {
        var stamps = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*.md", Options))
        {
            try
            {
                using var handle = File.OpenHandle(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                );
                var info = new FileInfo(path);
                stamps[Path.GetRelativePath(root, path).Replace('\\', '/')] = (
                    info.Length,
                    info.LastWriteTimeUtc.Ticks
                );
            }
            catch (FileNotFoundException)
            {
                // Deleted while scanning: the rebuild decides.
            }
            catch (DirectoryNotFoundException)
            {
                // Deleted while scanning: the rebuild decides.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unreadable.Add(Path.GetRelativePath(root, path).Replace('\\', '/'));
            }
        }

        return stamps;
    }

    /// <summary>Gets the paths whose stamp differs, or that exist in only one of the two.</summary>
    public static List<string> Changed(
        Dictionary<string, (long Length, long Ticks)> before,
        Dictionary<string, (long Length, long Ticks)> after
    ) =>
        [
            .. before
                .Where(p => !after.TryGetValue(p.Key, out var other) || other != p.Value)
                .Select(p => p.Key)
                .Concat(after.Keys.Where(k => !before.ContainsKey(k)))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
}
