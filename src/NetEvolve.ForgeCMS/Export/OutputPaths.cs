namespace NetEvolve.ForgeCMS.Export;

using NetEvolve.ForgeCMS.Routing;

/// <summary>Maps site addresses to file paths below the output directory, and checks the directory itself.</summary>
internal static class OutputPaths
{
    /// <summary>The longest full file path that is written (safe for Windows).</summary>
    internal const int MaxPathLength = 240;

    private const string FileName = "index.html";

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "CONIN$",
        "CONOUT$",
        "COM0",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT0",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9",
    };

    /// <summary>
    /// How file paths are compared: ignoring case on Windows, exact elsewhere. Ordinal-ignore-case matches NTFS
    /// (simple per-character case folding); it does not model normalization forms or locale rules, which is the limit.
    /// </summary>
    internal static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The directory segments of an address (empty for <c>/</c>), or <see langword="null"/> when it is not allowed.</summary>
    internal static string[]? Segments(string address)
    {
        if (!RequestPaths.IsAcceptable(address) || (address.Length > 1 && address[^1] == '/'))
        {
            return null;
        }

        var segments = address == "/" ? [] : address[1..].Split('/');
        return segments.All(IsSafeSegment) ? segments : null;
    }

    /// <summary>
    /// Builds the file path of an address and checks, after full normalization, that it lies inside
    /// <paramref name="root"/>.
    /// </summary>
    internal static string? FilePath(string root, string address)
    {
        if (Segments(address) is not { } segments)
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine([root, .. segments, FileName]));
        return full.Length <= MaxPathLength && full.StartsWith(root + Path.DirectorySeparatorChar, Comparison)
            ? full
            : null;
    }

    /// <summary>Checks whether <paramref name="path"/> equals <paramref name="parent"/> or lies below it.</summary>
    internal static bool IsSameOrBelow(string path, string parent) =>
        string.Equals(path, parent, Comparison)
        || path.StartsWith(
            parent[^1] == Path.DirectorySeparatorChar ? parent : parent + Path.DirectorySeparatorChar,
            Comparison
        );

    /// <summary>The full path with every existing symbolic link on it replaced by its target.</summary>
    internal static string RealPath(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var current = Path.GetPathRoot(full) ?? string.Empty;
        foreach (
            var part in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        )
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = new DirectoryInfo(current);
            if (info.Exists && info.ResolveLinkTarget(true) is { } target)
            {
                current = Path.TrimEndingDirectorySeparator(target.FullName);
            }
        }

        return current;
    }

    private static bool IsSafeSegment(string segment)
    {
        if (segment.Length == 0 || segment is "." or ".." || segment[^1] is '.' or ' ')
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (c is ':' or '*' or '?' or '"' or '<' or '>' or '|' or '\\' || char.IsControl(c))
            {
                return false;
            }
        }

        var dot = segment.IndexOf('.', StringComparison.Ordinal);
        return !Reserved.Contains((dot < 0 ? segment : segment[..dot]).TrimEnd(' '));
    }
}
