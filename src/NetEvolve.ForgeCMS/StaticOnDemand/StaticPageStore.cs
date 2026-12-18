namespace NetEvolve.ForgeCMS.StaticOnDemand;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The files of static on demand. Layout below the marked directory: <c>forgecms-static.marker</c> and <c>pages/</c>; only
/// <c>pages/</c> is ever written to or deleted from. The store remembers every file it wrote in this process; only those
/// are read back, so a file that appeared by other means is never served.
/// </summary>
internal sealed partial class StaticPageStore(IOptions<ForgeCmsOptions> options, ILogger<StaticPageStore> logger)
{
    internal const string MarkerName = "forgecms-static.marker";
    internal const string MarkerText =
        "ForgeCMS static on demand store. Files below pages/ are written and deleted by ForgeCMS.";
    internal const string PagesName = "pages";

    private const string FileName = "index.html";
    private const int MaxMarkerBytes = 1024;

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _files = new(OutputPaths.PathComparer);
    private string? _pages;
    private string? _realPages;
    private long _generation;
    private long _bytes;
    private bool _warnedBound;

    private readonly record struct Entry(string Address, long Size, DateTime WrittenUtc);

    internal bool IsActive => _pages is not null && !(options.Value.PageCacheDuration <= TimeSpan.Zero);

    /// <summary>Counts every change; a write that started before a change is dropped.</summary>
    internal long Generation => Volatile.Read(ref _generation);

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _files.Count;
            }
        }
    }

    /// <summary>
    /// Prepares the validated directory: creates it with the marker, or checks the marker and deletes what ForgeCMS wrote.
    /// Anything that is not ours stops the start.
    /// </summary>
    internal void Initialize(string directory)
    {
        var marker = Path.Combine(directory, MarkerName);
        var pages = Path.Combine(directory, PagesName);
        if (!Directory.Exists(directory) || !Directory.EnumerateFileSystemEntries(directory).Any())
        {
            _ = Directory.CreateDirectory(directory);
            File.WriteAllText(marker, MarkerText);
        }
        else
        {
            if (!IsOurMarker(marker))
            {
                throw new InvalidOperationException(
                    "Static on demand is refused: the directory is not empty and carries no valid ForgeCMS marker file."
                );
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var name = Path.GetFileName(entry);
                if (name != MarkerName && name != PagesName)
                {
                    throw new InvalidOperationException(
                        $"Static on demand is refused: the directory holds an entry that ForgeCMS did not write ('{LogText.Clean(name)}'). Nothing was deleted."
                    );
                }
            }

            if (Directory.Exists(pages))
            {
                if (new DirectoryInfo(pages).LinkTarget is not null)
                {
                    throw new InvalidOperationException("Static on demand is refused: 'pages' is a symbolic link.");
                }

                Verify(pages);
                Delete(pages);
            }
        }

        _ = Directory.CreateDirectory(pages);
        lock (_gate)
        {
            _files.Clear();
            _bytes = 0;
            _realPages = OutputPaths.RealPath(pages);
            _pages = pages;
        }
    }

    /// <summary>Reads the stored page of <paramref name="area"/> and <paramref name="address"/>, or <see langword="null"/>.</summary>
    internal async ValueTask<byte[]?> TryReadAsync(string area, string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsActive || PathOf(area, address) is not { } file)
        {
            return null;
        }

        Entry entry;
        lock (_gate)
        {
            if (!_files.TryGetValue(file, out entry) || entry.Address != address)
            {
                return null;
            }
        }

        if (options.Value.PageCacheDuration is { } maxAge && DateTime.UtcNow - entry.WrittenUtc > maxAge)
        {
            return null;
        }

        try
        {
            var info = new FileInfo(file);
            if (
                info.LinkTarget is not null
                || !info.Exists
                || info.Length != entry.Size
                || !IsInside(Path.GetDirectoryName(file)!)
            )
            {
                return null;
            }

            return await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogReadFailed(logger, ex);
            return null;
        }
    }

    /// <summary>
    /// Writes a page atomically (temporary file in the same directory, then rename). Nothing is written when the bounds are
    /// reached, when a change happened since <paramref name="generation"/> or when anything fails; a failure only logs.
    /// </summary>
    internal async ValueTask TryWriteAsync(
        string area,
        string address,
        byte[] body,
        long generation,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (!IsActive || body.Length > StaticExporter.MaxFileBytes || PathOf(area, address) is not { } file)
        {
            return;
        }

        if (!Admit(file, address, body.Length))
        {
            return;
        }

        string? temp = null;
        try
        {
            var directory = Path.GetDirectoryName(file)!;
            CreateDirectories(directory);
            if (new FileInfo(file).LinkTarget is not null || !IsInside(directory))
            {
                throw new IOException("The target file is a symbolic link or lies outside the store.");
            }

            temp = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
            var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await using (target.ConfigureAwait(false))
            {
                await target.WriteAsync(body, ct).ConfigureAwait(false);
            }

            lock (_gate)
            {
                if (generation != _generation || _pages is null || !Admit(file, address, body.Length, locked: true))
                {
                    return;
                }

                File.Move(temp, file, true);
                temp = null;
                _bytes += body.Length - (_files.TryGetValue(file, out var old) ? old.Size : 0);
                _files[file] = new Entry(address, body.Length, DateTime.UtcNow);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (generation == Generation)
            {
                LogWriteFailed(logger, ex);
            }
        }
        finally
        {
            if (temp is not null)
            {
                TryDelete(temp);
            }
        }
    }

    /// <summary>Forgets and deletes every stored page. Called for every content, asset or configuration change.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            _ = Interlocked.Increment(ref _generation);
            _files.Clear();
            _bytes = 0;
            _warnedBound = false;
            if (_pages is null)
            {
                return;
            }

            try
            {
                Delete(_pages);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Harmless for correctness: only files in the index are read, and a later write replaces the file.
                LogClearFailed(logger, ex);
            }
        }
    }

    private string? PathOf(string area, string address)
    {
        if (_pages is null)
        {
            return null;
        }

        var folder = address.Length > 1 && address[^1] == '/' ? address[..^1] : address;
        return OutputPaths.FilePath(Path.Combine(_pages, area), folder) is { } file && IsSameOrBelowPages(file)
            ? file
            : null;
    }

    private bool IsSameOrBelowPages(string file) => OutputPaths.IsSameOrBelow(file, _pages!);

    // The directory must still lie inside the store after every symbolic link on its path is resolved.
    private bool IsInside(string directory) =>
        _realPages is not null && OutputPaths.IsSameOrBelow(OutputPaths.RealPath(directory), _realPages);

    private bool Admit(string file, string address, int size, bool locked = false)
    {
        if (!locked)
        {
            Monitor.Enter(_gate);
        }

        try
        {
            var known = _files.TryGetValue(file, out var old);
            if (known && old.Address != address)
            {
                // Two addresses on one file (case-insensitive file system): the first one keeps it.
                return false;
            }

            var count = _files.Count + (known ? 0 : 1);
            var bytes = _bytes - (known ? old.Size : 0) + size;
            if (count > options.Value.StaticOnDemand.MaxFiles || bytes > options.Value.StaticOnDemand.MaxBytes)
            {
                if (!_warnedBound)
                {
                    _warnedBound = true;
                    LogBoundReached(
                        logger,
                        options.Value.StaticOnDemand.MaxFiles,
                        options.Value.StaticOnDemand.MaxBytes
                    );
                }

                return false;
            }

            return true;
        }
        finally
        {
            if (!locked)
            {
                Monitor.Exit(_gate);
            }
        }
    }

    private void CreateDirectories(string directory)
    {
        var current = _pages!;
        foreach (var part in Path.GetRelativePath(_pages!, directory).Split(Path.DirectorySeparatorChar))
        {
            current = part == "." ? current : Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (info.LinkTarget is not null)
            {
                throw new IOException("A directory on the path is a symbolic link.");
            }

            if (!info.Exists)
            {
                info.Create();
            }
        }
    }

    private static bool IsOurMarker(string marker)
    {
        var info = new FileInfo(marker);
        return info.Exists
            && info.LinkTarget is null
            && info.Length <= MaxMarkerBytes
            && File.ReadAllText(marker) == MarkerText;
    }

    // Everything below pages/ must be what this feature writes: directories, index.html and temporary files. Never follows a link.
    private static void Verify(string directory)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            var name = Path.GetFileName(entry);
            FileSystemInfo info = Directory.Exists(entry) ? new DirectoryInfo(entry) : new FileInfo(entry);
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException(
                    $"Static on demand is refused: the store holds a symbolic link ('{LogText.Clean(name)}'). Nothing was deleted."
                );
            }

            if (info is DirectoryInfo)
            {
                Verify(entry);
            }
            else if (
                name != FileName
                && !(name.StartsWith('.', StringComparison.Ordinal) && name.EndsWith(".tmp", StringComparison.Ordinal))
            )
            {
                throw new InvalidOperationException(
                    $"Static on demand is refused: the store holds a file that ForgeCMS did not write ('{LogText.Clean(name)}'). Nothing was deleted."
                );
            }
        }
    }

    // Deletes the content of a directory, bottom up. A link is removed itself and never followed.
    private static void Delete(string directory)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory).ToList())
        {
            var isDirectory = Directory.Exists(entry);
            FileSystemInfo info = isDirectory ? new DirectoryInfo(entry) : new FileInfo(entry);
            if (isDirectory && info.LinkTarget is null && !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                Delete(entry);
                Directory.Delete(entry);
            }
            else if (isDirectory)
            {
                Directory.Delete(entry);
            }
            else
            {
                File.Delete(entry);
            }
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file is removed with the store at the next start.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A stored page could not be read; it is rendered instead.")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A rendered page could not be stored; it is served from memory only."
    )]
    private static partial void LogWriteFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The stored pages could not all be deleted after a change; they are no longer served."
    )]
    private static partial void LogClearFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Static on demand reached its bound of {MaxFiles} files or {MaxBytes} bytes; further pages are served from memory only."
    )]
    private static partial void LogBoundReached(ILogger logger, int maxFiles, long maxBytes);
}
