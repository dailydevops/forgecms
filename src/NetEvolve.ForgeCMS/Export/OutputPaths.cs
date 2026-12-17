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

    private static readonly HashSet<string> ActiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "_headers",
        "_redirects",
        "web.config",
    };

    private static readonly HashSet<string> ActiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".html",
        ".htm",
        ".xhtml",
        ".xht",
        ".shtml",
        ".mht",
        ".mhtml",
        ".svg",
        ".svgz",
        ".xml",
        ".xsl",
        ".xslt",
        ".js",
        ".mjs",
        ".css",
        ".wasm",
        ".swf",
        ".hta",
    };

    private static StringComparison Comparison =>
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
    /// <paramref name="root"/>. A page address maps to <c>&lt;address&gt;/index.html</c>; with <paramref name="asset"/>
    /// the address names the file itself.
    /// </summary>
    internal static string? FilePath(string root, string address, bool asset = false)
    {
        if (Segments(address) is not { } segments || (asset && segments.Length == 0))
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine([root, .. segments, .. asset ? Array.Empty<string>() : [FileName]]));
        return full.Length <= MaxPathLength && full.StartsWith(root + Path.DirectorySeparatorChar, Comparison)
            ? full
            : null;
    }

    /// <summary>Compares file paths the way the file system of this platform most likely does.</summary>
    internal static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    /// <summary>
    /// Checks whether a static host may treat the file as plain data. A file name that a browser would run or that a
    /// static host reads as configuration (HTML, SVG, XML, scripts, style sheets, dot files, <c>_headers</c>,
    /// <c>_redirects</c>, <c>web.config</c>) is refused, whatever media type the store holds for it.
    /// </summary>
    internal static bool IsPlainDataName(string fileName) =>
        fileName.Length > 0
        && fileName[0] != '.'
        && !ActiveNames.Contains(fileName)
        && !ActiveExtensions.Contains(Path.GetExtension(fileName));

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
