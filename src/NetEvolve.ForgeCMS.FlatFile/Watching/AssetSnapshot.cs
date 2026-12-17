namespace NetEvolve.ForgeCMS.FlatFile.Watching;

using System.Security.Cryptography;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.FlatFile.Assets;
using NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>
/// The watcher's own picture of <c>media/</c> (companion files included) and the page-local assets. A scan hashes
/// only files whose size or modification time changed and returns the difference to the previous scan. Symbolic
/// links are never followed; dot-files and editor swap files are ignored. Not thread-safe: the caller holds the
/// write lock of the asset store.
/// </summary>
internal sealed class AssetSnapshot(PathGuard guard)
{
    private const string MediaFolder = "media";

    private Dictionary<string, AssetFileState> _files = new(StringComparer.Ordinal);

    public bool IsBaselined { get; private set; }

    /// <summary>Takes the first picture; nothing is reported for it.</summary>
    public void Baseline(IEnumerable<string> pageAssets)
    {
        _ = Scan(pageAssets, []);
        IsBaselined = true;
    }

    /// <summary>
    /// Scans the files and returns what changed since the last scan. A file that cannot be read keeps its old
    /// state and is added to <paramref name="unreadable"/>.
    /// </summary>
    public IReadOnlyList<AssetChange> Scan(IEnumerable<string> pageAssets, ICollection<string> unreadable)
    {
        var next = new Dictionary<string, AssetFileState>(StringComparer.Ordinal);
        foreach (var path in MediaFiles().Concat(pageAssets))
        {
            _ = _files.TryGetValue(path, out var old);
            var failed = false;
            if (TryStat(path, old, out var state, ref failed))
            {
                next[path] = state;
            }
            else if (failed)
            {
                unreadable.Add(path);
                if (old != default)
                {
                    next[path] = old;
                }
            }
        }

        KeepUnreadable(next, unreadable);
        var changes = Diff(_files, next);
        _files = next;
        return changes;
    }

    // A file missing from the scan is only deleted when its folder can be read; below a folder that cannot be
    // read the previous state stays and the folder is reported once.
    private void KeepUnreadable(Dictionary<string, AssetFileState> next, ICollection<string> unreadable)
    {
        var blocked = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (path, old) in _files)
        {
            if (!next.ContainsKey(path) && UnreadableAncestor(path, blocked) is { } folder)
            {
                next[path] = old;
                if (blocked[folder] is false)
                {
                    blocked[folder] = true;
                    unreadable.Add(folder);
                }
            }
        }
    }

    // The nearest existing folder above the path, if it cannot be listed; null when it can (or the path is invalid).
    private string? UnreadableAncestor(string path, Dictionary<string, bool> blocked)
    {
        var folder = path;
        while ((folder = folder[..Math.Max(folder.AsSpan().LastIndexOf((char)47), 0)]).Length > 0)
        {
            if (blocked.ContainsKey(folder))
            {
                return folder;
            }

            try
            {
                var full = guard.Resolve(folder);
                if (!Directory.Exists(full))
                {
                    continue;
                }

                using var entries = Directory.EnumerateFileSystemEntries(full).GetEnumerator();
                _ = entries.MoveNext();
                return null;
            }
            catch (InvalidContentPathException)
            {
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                blocked[folder] = false;
                return folder;
            }
        }

        return null;
    }

    /// <summary>Takes over the state of an asset (and its companion) the asset store just wrote or deleted.</summary>
    public void Refresh(string path)
    {
        if (!IsBaselined)
        {
            return;
        }

        foreach (var file in new[] { path, path + AssetNames.CompanionSuffix })
        {
            _ = _files.Remove(file);
            var failed = false;
            if (TryStat(file, default, out var state, ref failed))
            {
                _files[file] = state;
            }
        }
    }

    private static List<AssetChange> Diff(
        Dictionary<string, AssetFileState> previous,
        Dictionary<string, AssetFileState> current
    )
    {
        var changes = new List<AssetChange>();
        var touched = new HashSet<string>(StringComparer.Ordinal);
        var companions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, state) in current)
        {
            var known = previous.TryGetValue(path, out var old);
            if (known && old.Hash == state.Hash)
            {
                continue;
            }

            if (IsCompanion(path))
            {
                _ = companions.Add(path[..^AssetNames.CompanionSuffix.Length]);
            }
            else
            {
                _ = touched.Add(path);
                changes.Add(new(path, known ? ChangeKind.Updated : ChangeKind.Created, state.Hash));
            }
        }

        foreach (var path in previous.Keys.Where(p => !current.ContainsKey(p)))
        {
            if (IsCompanion(path))
            {
                _ = companions.Add(path[..^AssetNames.CompanionSuffix.Length]);
            }
            else
            {
                _ = touched.Add(path);
                changes.Add(new(path, ChangeKind.Deleted, null));
            }
        }

        // A companion file names the media type; its change is an update of the asset unless the asset itself changed.
        foreach (var asset in companions.Where(a => !touched.Contains(a) && current.ContainsKey(a)))
        {
            changes.Add(new(asset, ChangeKind.Updated, current[asset].Hash));
        }

        return [.. changes.OrderBy(c => c.Path, StringComparer.Ordinal)];
    }

    private static bool IsCompanion(string path) => path.EndsWith(AssetNames.CompanionSuffix, StringComparison.Ordinal);

    private static bool IsIgnored(string name) =>
        name.StartsWith('.', StringComparison.Ordinal)
        || name.EndsWith('~', StringComparison.Ordinal)
        || name.EndsWith(".swp", StringComparison.Ordinal)
        || name.EndsWith(".swx", StringComparison.Ordinal);

    private bool TryStat(string path, AssetFileState old, out AssetFileState state, ref bool failed)
    {
        state = default;
        try
        {
            var info = new FileInfo(guard.Resolve(path));
            if (!info.Exists)
            {
                return false;
            }

            var ticks = info.LastWriteTimeUtc.Ticks;
            if (old != default && old.Length == info.Length && old.ModifiedTicks == ticks)
            {
                state = old;
                return true;
            }

            state = new AssetFileState(info.Length, ticks, HashOf(info.FullName));
            return true;
        }
        catch (InvalidContentPathException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = true;
            return false;
        }
    }

    private static string HashOf(string full)
    {
        using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    // Files below media/ that are assets or companions of assets; hidden entries and links are skipped.
    private List<string> MediaFiles()
    {
        var result = new List<string>();
        try
        {
            var root = guard.Resolve(MediaFolder);
            if (Directory.Exists(root))
            {
                Walk(new DirectoryInfo(root), MediaFolder, result);
            }
        }
        catch (InvalidContentPathException)
        {
            // media/ is a symbolic link: nothing below it is watched.
        }

        return result;
    }

    // A folder that cannot be listed adds nothing; Scan keeps the previous state of its files.
    private static void Walk(DirectoryInfo directory, string relative, List<string> result)
    {
        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = directory.EnumerateFileSystemInfos().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            var path = relative + "/" + entry.Name;
            if (IsIgnored(entry.Name) || PathGuard.IsLink(entry))
            {
                continue;
            }

            if (entry is DirectoryInfo child)
            {
                Walk(child, path, result);
            }
            else if (
                AssetPath.TryCreate(path, out _)
                && (
                    !AssetNames.IsForbidden(path)
                    || (IsCompanion(path) && !AssetNames.IsForbidden(path[..^AssetNames.CompanionSuffix.Length]))
                )
            )
            {
                result.Add(path);
            }
        }
    }
}
