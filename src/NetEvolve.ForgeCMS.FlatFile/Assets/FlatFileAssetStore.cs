namespace NetEvolve.ForgeCMS.FlatFile.Assets;

using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Localization;
using NetEvolve.ForgeCMS.FlatFile.Lookup;
using NetEvolve.ForgeCMS.FlatFile.Watching;

/// <summary>
/// Stores assets as files below the content root. Writes and deletes are only possible below <c>media/</c>;
/// page-local files beside an <c>index.md</c> are read and listed only. Every path goes through
/// <see cref="PathGuard"/>. Markdown, YAML, companion files and dot-files are never addressable. The media type
/// supplied on save must be on the allow-list (<see cref="AssetMediaTypes"/>) and is kept in a companion file
/// <c>&lt;name&gt;.&lt;ext&gt;.meta.json</c>; without one the type comes from the extension.
/// </summary>
public sealed partial class FlatFileAssetStore : IAssetStore, IDisposable
{
    private const string MediaFolder = "media";
    private const string MediaPrefix = MediaFolder + "/";
    private const int MaxCompanionBytes = 4096;

    // On file systems that ignore case, request paths can name one file in many ways; this bounds the cache.
    private const int MaxCachedVersions = 10_000;

    // A younger file is hashed every time: a second write within one timestamp tick would not change its state.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, AssetFileState> _versions = new(StringComparer.Ordinal);

    private readonly PathGuard _guard;
    private readonly ISiteConfigurationProvider _configuration;
    private readonly long _maxBytes;
    private readonly ILogger<FlatFileAssetStore> _logger;
    private readonly IContentDiagnosticsSink? _sink;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HashSet<string> _pageAssets = [];

    /// <summary>Initializes a new instance of the <see cref="FlatFileAssetStore"/> class and finds the page-local assets.</summary>
    /// <param name="guard">The path guard of the content root.</param>
    /// <param name="configuration">The site configuration that defines the collections.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="sink">The diagnostics sink, or <see langword="null"/> when none is registered; the store then only logs.</param>
    public FlatFileAssetStore(
        PathGuard guard,
        ISiteConfigurationProvider configuration,
        IOptions<FlatFileOptions> options,
        ILogger<FlatFileAssetStore> logger,
        IContentDiagnosticsSink? sink = null
    )
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _guard = guard;
        _configuration = configuration;
        _maxBytes = options.Value.MaxAssetBytes;
        _logger = logger;
        _sink = sink;
        Rebuild();
    }

    /// <inheritdoc/>
    public async ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Require(path);

        var relative = path.Value;
        var media = relative.StartsWith(MediaPrefix, StringComparison.Ordinal);
        if (AssetNames.IsForbidden(relative) || !(media || Volatile.Read(ref _pageAssets).Contains(relative)))
        {
            return null;
        }

        string full;
        try
        {
            full = _guard.Resolve(relative);
        }
        catch (InvalidContentPathException ex)
        {
            Log(
                new(ContentDiagnostic.SymbolicLink, ex.Message, relative)
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "blocked"),
                        ("file", relative),
                        ("detail", ex.Message)
                    ),
                }
            );
            return null;
        }

        var file = new FileInfo(full);
        if (!file.Exists)
        {
            _ = _versions.TryRemove(relative, out _);
            return null;
        }

        var info = await InfoAsync(relative, file, media, ct).ConfigureAwait(false);
        return new AssetHandle(info, _ =>
            ValueTask.FromResult<Stream>(
                new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true)
            )
        );
    }

    /// <inheritdoc/>
    public async ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);

        var candidates = new List<(string Path, bool Media)>();
        candidates.AddRange(ScanMedia().Select(p => (p, true)));
        candidates.AddRange(Volatile.Read(ref _pageAssets).Select(p => (p, false)));

        var matches = new List<(string Path, bool Media, string Type)>();
        foreach (var (relative, media) in candidates.OrderBy(c => c.Path, StringComparer.Ordinal))
        {
            if (query.PathPrefix is not null && !relative.StartsWith(query.PathPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string full;
            try
            {
                full = _guard.Resolve(relative);
            }
            catch (InvalidContentPathException ex)
            {
                Log(
                    new(ContentDiagnostic.SymbolicLink, ex.Message, relative)
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "blocked"),
                            ("file", relative),
                            ("detail", ex.Message)
                        ),
                    }
                );
                continue;
            }

            if (!File.Exists(full))
            {
                continue;
            }

            var type = TypeOf(relative, full, media);
            if (query.ContentType is null || string.Equals(type, query.ContentType, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add((relative, media, type));
            }
        }

        var items = new List<AssetInfo>();
        foreach (var (relative, _, type) in matches.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize))
        {
            var file = new FileInfo(_guard.Resolve(relative));
            items.Add(await BuildInfoAsync(relative, file, type, ct).ConfigureAwait(false));
        }

        return new PagedResult<AssetInfo>(items, matches.Count, query.Page, query.PageSize);
    }

    /// <inheritdoc/>
    public async ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Require(path);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        if (!AssetMediaTypes.TryGetAllowed(contentType, out var type))
        {
            throw new ArgumentException($"The media type '{contentType}' is not allowed.", nameof(contentType));
        }

        var relative = path.Value;
        var full = ResolveWritable(path);
        var bytes = await ReadLimitedAsync(content, ct).ConfigureAwait(false);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _ = _versions.TryRemove(relative, out _);
            if (!File.Exists(full))
            {
                if (expectedVersion is not null)
                {
                    throw new AssetNotFoundException(path);
                }
            }
            else if (
                expectedVersion is null
                || await VersionOfFileAsync(full, ct).ConfigureAwait(false) != expectedVersion.Value.Value
            )
            {
                throw new AssetConflictException(path);
            }

            // Companion first: a crash between the two writes leaves no asset (new) or the old bytes with a
            // type from the allow-list (overwrite), never an asset with an unlisted type.
            var companion = full + AssetNames.CompanionSuffix;
            var previous =
                File.Exists(companion) && !PathGuard.IsLink(new FileInfo(companion))
                    ? await File.ReadAllBytesAsync(companion, ct).ConfigureAwait(false)
                    : null;
            await AtomicFileWriter
                .WriteAsync(companion, JsonSerializer.SerializeToUtf8Bytes(new { contentType = type }), ct)
                .ConfigureAwait(false);
            try
            {
                await AtomicFileWriter.WriteAsync(full, bytes, ct).ConfigureAwait(false);
            }
            catch
            {
                if (previous is null)
                {
                    File.Delete(companion);
                }
                else
                {
                    await AtomicFileWriter
                        .WriteAsync(companion, previous, CancellationToken.None)
                        .ConfigureAwait(false);
                }

                throw;
            }

            ClearCompanionReport(relative);
            Written?.Invoke(relative);
            return await BuildInfoAsync(relative, new FileInfo(full), type, ct).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Require(path);

        var full = ResolveWritable(path);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _ = _versions.TryRemove(path.Value, out _);
            if (!File.Exists(full))
            {
                throw new AssetNotFoundException(path);
            }

            if (await VersionOfFileAsync(full, ct).ConfigureAwait(false) != expectedVersion.Value)
            {
                throw new AssetConflictException(path);
            }

            File.Delete(full);
            File.Delete(full + AssetNames.CompanionSuffix);
            ClearCompanionReport(path.Value);
            Written?.Invoke(path.Value);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Releases the write lock.</summary>
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Raised with the relative path of an asset after the store saved or deleted it, while the write lock is
    /// still held. Lets the file watcher (WP-112) absorb the store's own writes instead of reporting them again.
    /// </summary>
    internal event Action<string>? Written;

    /// <summary>Gets the write lock; the file watcher holds it while it scans, so a scan never sees half a write.</summary>
    internal SemaphoreSlim WriteLock => _gate;

    /// <summary>Gets the page-local assets found by the last scan.</summary>
    internal IReadOnlyCollection<string> PageAssets => Volatile.Read(ref _pageAssets);

    /// <summary>
    /// Scans the collection folders and language folders again for page-local assets (non-Markdown files directly beside an
    /// <c>index.md</c>, as defined by the page lookup). Used by the file watcher (WP-112).
    /// </summary>
    internal void Rebuild()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var diagnostics = new ConcurrentBag<ContentDiagnostic>();
        var configuration = _configuration.Current;
        var languages = new FileLanguages(configuration);
        foreach (var collection in configuration.Collections)
        {
            try
            {
                // A collection folder that is a link or escapes the root is reported as before; the scan alone skips it silently.
                _ = _guard.Resolve(collection.Folder);
                // The same scan as the route index: the collection folder and the language folders above it.
                var scanned = new ConcurrentBag<ContentDiagnostic>();
                var (pages, assets) = languages.Scan(_guard, configuration, collection, true, scanned);
                foreach (var d in scanned.Where(d => !IsLanguageReport(d)))
                {
                    diagnostics.Add(d);
                }

                var prefix = collection.Folder + "/";
                foreach (var language in languages.Active ? languages.Languages.Cast<SiteLanguage?>() : [null])
                {
                    // A language folder's file wins silently over the shared file of the same name.
                    var specific = assets.Where(a => a.InLanguageFolder && a.Language == language).ToList();
                    var specificNeutral = specific.Select(a => a.Neutral).ToHashSet(StringComparer.Ordinal);
                    var chosen = specific
                        .Concat(assets.Where(a => !a.InLanguageFolder && !specificNeutral.Contains(a.Neutral)))
                        .ToList();
                    var real = chosen.ToDictionary(a => a.Neutral, a => a.Real, StringComparer.Ordinal);
                    var lookup = pages
                        .Where(p => p.Language == language)
                        .Select(p => new LookupFile(p.Neutral[prefix.Length..], new Dictionary<string, object?>()))
                        .Concat(chosen.Select(a => new LookupFile(a.Neutral[prefix.Length..])));
                    foreach (var entry in ContentIndexBuilder.Build(collection, lookup).Entries)
                    {
                        if (
                            entry.Kind == LookupEntryKind.PageAsset
                            && real.TryGetValue(entry.Path.Value, out var path)
                            && !AssetNames.IsForbidden(path)
                        )
                        {
                            _ = found.Add(path);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is InvalidContentPathException or IOException or UnauthorizedAccessException)
            {
                Log(
                    new(ContentDiagnostic.Unreadable, ex.Message, collection.Folder)
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", collection.Folder), ("detail", ex.Message)),
                    }
                );
            }
        }

        foreach (var d in diagnostics)
        {
            Log(d);
        }

        // Companion problems of the media files are part of the same whole-owner replacement, so they disappear
        // when the file is fixed or deleted; the collector bounds the total.
        // ponytail: reads every companion per rebuild (each at most 4096 bytes); a per-file cache if media/ grows huge.
        ReadMediaCompanions(diagnostics);

        ContentDiagnosticReporter.ReportAll(_sink, _logger, ContentDiagnosticReporter.AssetOwner, diagnostics);
        ContentDiagnosticReporter.Rebuilt(_sink, _logger);
        Volatile.Write(ref _pageAssets, found);
    }

    // Language problems of the layout belong to the content owner; the asset owner keeps the file problems.
    private static bool IsLanguageReport(ContentDiagnostic d) =>
        d.Code
            is ContentDiagnosticCodes.UnknownLanguage
                or ContentDiagnosticCodes.ConflictingLanguage
                or ContentDiagnostic.DuplicateRoute;

    private void ReadMediaCompanions(ConcurrentBag<ContentDiagnostic> found)
    {
        foreach (var media in ScanMedia(report: false))
        {
            try
            {
                var companion = new FileInfo(_guard.Resolve(media) + AssetNames.CompanionSuffix);
                if (companion.Exists)
                {
                    _ = ReadCompanion(companion, media, found);
                }
            }
            catch (InvalidContentPathException)
            {
                // Already reported by ScanMedia or the symbolic-link rules; nothing to read.
            }
        }
    }

    // A save or delete changes the companion at once; its entries must not wait for the next scan.
    private void ClearCompanionReport(string relative) =>
        ContentDiagnosticReporter.ReportFile(
            _sink,
            _logger,
            ContentDiagnosticReporter.AssetOwner,
            relative + AssetNames.CompanionSuffix,
            []
        );

    [LoggerMessage(Level = LogLevel.Warning, Message = "Asset problem {Code} in '{Path}': {Reason}")]
    private static partial void LogDiagnostic(ILogger logger, string code, string path, string reason);

    private static void Require(AssetPath path)
    {
        if (path.Value is null)
        {
            throw new ArgumentException("The asset path is not initialized.", nameof(path));
        }
    }

    private void Emit(ConcurrentBag<ContentDiagnostic>? found, ContentDiagnostic d)
    {
        Log(d);
        found?.Add(d);
    }

    private void Log(ContentDiagnostic d) =>
        LogDiagnostic(
            _logger,
            ContentDiagnosticText.Clean(d.Code),
            ContentDiagnosticText.Clean(d.Path),
            ContentDiagnosticText.Clean(d.Message)
        );

    // Writes and deletes: only below media/, never a forbidden name, never through a link.
    private string ResolveWritable(AssetPath path)
    {
        var relative = path.Value;
        if (!relative.StartsWith(MediaPrefix, StringComparison.Ordinal) || AssetNames.IsForbidden(relative))
        {
            throw new InvalidAssetPathException(relative, "Assets can only be written below 'media/'.");
        }

        try
        {
            return _guard.Resolve(relative);
        }
        catch (InvalidContentPathException ex)
        {
            throw new InvalidAssetPathException(relative, ex.Message);
        }
    }

    // The limit is enforced while copying; Stream.Length is not trusted. Nothing touches the disk before it holds.
    private async Task<byte[]> ReadLimitedAsync(Stream content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > _maxBytes)
            {
                throw new ArgumentException($"The asset exceeds the limit of {_maxBytes} bytes.", nameof(content));
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        return buffer.ToArray();
    }

    private static async Task<string> VersionOfFileAsync(string full, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        await using var _ = stream.ConfigureAwait(false);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
    }

    // The version of Get and List: the hash is reused while size and modification time stay the same (the rule of the
    // watcher), so only a new or changed file is read. Save and Delete always compare the bytes.
    // ponytail: a same-size replacement whose modification time equals the old one is not seen until a restart or a
    // save or delete of the path; .NET exposes no change time or inode to tell it apart.
    private async ValueTask<string> CachedVersionAsync(string relative, FileInfo file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new AssetFileState(file.Length, file.LastWriteTimeUtc.Ticks, string.Empty);
        if (
            _versions.TryGetValue(relative, out var known)
            && known.Length == state.Length
            && known.ModifiedTicks == state.ModifiedTicks
        )
        {
            return known.Hash;
        }

        var settled = DateTime.UtcNow - file.LastWriteTimeUtc >= SettleTime;
        var hash = await VersionOfFileAsync(file.FullName, ct).ConfigureAwait(false);
        var after = new FileInfo(file.FullName);
        if (
            settled
            && after.Exists
            && after.Length == state.Length
            && after.LastWriteTimeUtc.Ticks == state.ModifiedTicks
        )
        {
            if (_versions.Count >= MaxCachedVersions)
            {
                _versions.Clear();
            }

            _versions[relative] = state with { Hash = hash };
        }

        return hash;
    }

    private ValueTask<AssetInfo> InfoAsync(string relative, FileInfo file, bool media, CancellationToken ct) =>
        BuildInfoAsync(relative, file, TypeOf(relative, file.FullName, media), ct);

    private async ValueTask<AssetInfo> BuildInfoAsync(
        string relative,
        FileInfo file,
        string type,
        CancellationToken ct
    ) =>
        new()
        {
            // Paths of assets and content never collide (content is .md), so the id scheme of the content store is shared.
            Id = new AssetId(ContentIndex.DeriveId(relative)),
            Path = new AssetPath(relative),
            ContentType = type,
            Length = file.Length,
            Version = new AssetVersion(await CachedVersionAsync(relative, file, ct).ConfigureAwait(false)),
            LastModified = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
        };

    // Below media/ the companion file wins when it is valid and allowed; everything else falls back to the extension.
    private string TypeOf(string relative, string full, bool media)
    {
        if (media)
        {
            var companion = new FileInfo(full + AssetNames.CompanionSuffix);
            if (companion.Exists)
            {
                var type = ReadCompanion(companion, relative);
                if (type is not null)
                {
                    return type;
                }
            }
        }

        return AssetMediaTypes.FromExtension(relative);
    }

    private string? ReadCompanion(FileInfo companion, string relative, ConcurrentBag<ContentDiagnostic>? found = null)
    {
        var path = relative + AssetNames.CompanionSuffix;
        if (PathGuard.IsLink(companion))
        {
            Log(
                new(ContentDiagnostic.SymbolicLink, $"'{path}' is a symbolic link and is ignored.", path)
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "ignored"), ("file", path)),
                }
            );
            return null;
        }

        if (companion.Length > MaxCompanionBytes)
        {
            Emit(
                found,
                new(AssetDiagnosticCodes.InvalidCompanion, $"'{path}' is larger than {MaxCompanionBytes} bytes.", path)
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "tooLarge"),
                        ("file", path),
                        ("limit", MaxCompanionBytes.ToString(CultureInfo.InvariantCulture))
                    ),
                }
            );
            return null;
        }

        string? declared;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(companion.FullName));
            declared =
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("contentType", out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Emit(
                found,
                new(AssetDiagnosticCodes.InvalidCompanion, $"'{path}' cannot be read: {ex.Message}", path)
                {
                    Arguments = ContentDiagnosticArguments.Of(
                        ("kind", "unreadable"),
                        ("file", path),
                        ("detail", ex.Message)
                    ),
                }
            );
            return null;
        }

        if (declared is null)
        {
            Emit(
                found,
                new(AssetDiagnosticCodes.InvalidCompanion, $"'{path}' has no 'contentType' string.", path)
                {
                    Arguments = ContentDiagnosticArguments.Of(("kind", "noContentType"), ("file", path)),
                }
            );
            return null;
        }

        if (!AssetMediaTypes.TryGetAllowed(declared, out var allowed))
        {
            Emit(
                found,
                new(
                    AssetDiagnosticCodes.DisallowedMediaType,
                    $"'{path}' names the media type '{declared}', which is not allowed.",
                    path
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("file", path), ("mediaType", declared)),
                }
            );
            return null;
        }

        return allowed;
    }

    // Files below media/ without hidden entries, links and forbidden names; links are reported.
    private List<string> ScanMedia(bool report = true)
    {
        var result = new List<string>();
        string root;
        try
        {
            root = _guard.Resolve(MediaFolder);
        }
        catch (InvalidContentPathException ex)
        {
            if (report)
            {
                Log(
                    new(ContentDiagnostic.SymbolicLink, ex.Message, MediaFolder)
                    {
                        Arguments = ContentDiagnosticArguments.Of(
                            ("kind", "blocked"),
                            ("file", MediaFolder),
                            ("detail", ex.Message)
                        ),
                    }
                );
            }
            return result;
        }

        if (Directory.Exists(root))
        {
            Walk(new DirectoryInfo(root), MediaFolder, result, report);
        }

        return result;
    }

    private void Walk(DirectoryInfo directory, string relative, List<string> result, bool report)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            var path = relative + "/" + entry.Name;
            if (entry.Name[0] == '.')
            {
                continue;
            }

            if (PathGuard.IsLink(entry))
            {
                if (report)
                {
                    Log(
                        new(ContentDiagnostic.SymbolicLink, $"'{path}' is a symbolic link and is ignored.", path)
                        {
                            Arguments = ContentDiagnosticArguments.Of(("kind", "ignored"), ("file", path)),
                        }
                    );
                }
            }
            else if (entry is DirectoryInfo child)
            {
                Walk(child, path, result, report);
            }
            else if (!AssetNames.IsForbidden(path) && AssetPath.TryCreate(path, out _))
            {
                result.Add(path);
            }
        }
    }
}
