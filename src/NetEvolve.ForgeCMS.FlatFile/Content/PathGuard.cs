namespace NetEvolve.ForgeCMS.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Resolves relative paths below a root and rejects everything that leaves it (NFR-08): traversal, absolute paths
/// and symbolic links. The root itself may be a link; it is resolved once. Below the root every link is rejected.
/// </summary>
public sealed class PathGuard
{
    /// <summary>Initializes a new instance of the <see cref="PathGuard"/> class.</summary>
    /// <param name="root">The content root. A link as the root itself is resolved once here.</param>
    public PathGuard(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var target = new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true);
        Root = Path.TrimEndingDirectorySeparator(target?.FullName ?? full);
    }

    /// <summary>Gets the resolved, absolute root without trailing separator.</summary>
    public string Root { get; }

    /// <summary>Resolves a forward-slash relative path to an absolute path inside the root.</summary>
    /// <param name="relativePath">The relative path.</param>
    /// <returns>The absolute path.</returns>
    /// <exception cref="InvalidContentPathException">
    /// The path is empty, absolute, contains a backslash, an empty, <c>.</c> or <c>..</c> segment, leaves the root,
    /// or passes through a symbolic link.
    /// </exception>
    public string Resolve(string relativePath)
    {
        if (
            string.IsNullOrEmpty(relativePath)
            || relativePath.Contains('\\', StringComparison.Ordinal)
            || Path.IsPathRooted(relativePath)
        )
        {
            throw new InvalidContentPathException(relativePath);
        }

        var current = Root;
        foreach (var segment in relativePath.Split('/'))
        {
            if (segment is "" or "." or "..")
            {
                throw new InvalidContentPathException(relativePath);
            }

            current = Path.Combine(current, segment);
            if (IsLink(new FileInfo(current)))
            {
                throw new InvalidContentPathException(relativePath, "Symbolic links are not allowed.");
            }
        }

        return current.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? current
            : throw new InvalidContentPathException(relativePath);
    }

    /// <summary>Gets a value indicating whether a file system entry is a symbolic link.</summary>
    /// <param name="info">The entry.</param>
    /// <returns><see langword="true"/> for a symbolic link.</returns>
    public static bool IsLink(FileSystemInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        return info.LinkTarget is not null;
    }
}
