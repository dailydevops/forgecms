namespace NetEvolve.ForgeCMS.Import.WordPress;

using System.IO.Compression;

/// <summary>
/// The uploaded package: a bare WXR file, or a zip with the WXR file and an optional <c>uploads/</c> folder. Everything is read
/// into memory under hard limits and nothing is ever written to the file system, so an entry name cannot escape anywhere.
/// </summary>
internal sealed class WordPressSource : IAsyncDisposable
{
    internal const int MaxSourceBytes = 64 * 1024 * 1024;
    internal const int MaxXmlBytes = 32 * 1024 * 1024;
    internal const int MaxAssetBytes = 25 * 1024 * 1024;
    internal const long MaxTotalBytes = 128L * 1024 * 1024;
    internal const int MaxEntries = 5000;

    private readonly ZipArchive? _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _uploads = new(StringComparer.Ordinal);
    private long _total;

    private WordPressSource(MemoryStream xml, ZipArchive? zip)
    {
        Xml = xml;
        _zip = zip;
    }

    /// <summary>Gets the WXR document.</summary>
    public MemoryStream Xml { get; }

    /// <summary>Gets the number of archive entries ignored because their name is not safe.</summary>
    public int UnsafeEntries { get; private set; }

    /// <summary>Reads the package.</summary>
    /// <param name="source">The uploaded stream.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The package.</returns>
    /// <exception cref="InvalidDataException">The package is not usable or exceeds a limit.</exception>
    public static async ValueTask<WordPressSource> ReadAsync(Stream source, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var buffer = await CopyAsync(source, MaxSourceBytes, ct).ConfigureAwait(false);
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        if (!bytes.StartsWith("PK\x03\x04"u8))
        {
            buffer.Position = 0;
            return new WordPressSource(buffer, null);
        }

        var zip = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: false);
        try
        {
            if (zip.Entries.Count > MaxEntries)
            {
                throw new InvalidDataException("Too many entries.");
            }

            ZipArchiveEntry? xmlEntry = null;
            var unsafeEntries = 0;
            Dictionary<string, ZipArchiveEntry> uploads = new(StringComparer.Ordinal);
            long declared = 0;
            foreach (var entry in zip.Entries)
            {
                declared += entry.Length;
                if (declared > MaxTotalBytes)
                {
                    throw new InvalidDataException("The package is too large.");
                }

                if (entry.FullName[^1] == '/')
                {
                    continue;
                }

                if (!IsSafeName(entry.FullName))
                {
                    unsafeEntries++;
                    continue;
                }

                var name = entry.FullName;
                if (name.StartsWith("wp-content/", StringComparison.Ordinal))
                {
                    name = name["wp-content/".Length..];
                }

                if (name.StartsWith("uploads/", StringComparison.Ordinal))
                {
                    _ = uploads.TryAdd(name["uploads/".Length..], entry);
                }
                else if (xmlEntry is null && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    xmlEntry = entry;
                }
            }

            if (xmlEntry is null)
            {
                throw new InvalidDataException("The package contains no XML file.");
            }

            MemoryStream xml;
            var stream = await xmlEntry.OpenAsync(ct).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                xml = await CopyAsync(stream, MaxXmlBytes, ct).ConfigureAwait(false);
            }

            xml.Position = 0;
            var result = new WordPressSource(xml, zip) { UnsafeEntries = unsafeEntries };
            foreach (var (key, value) in uploads)
            {
                result._uploads.Add(key, value);
            }

            return result;
        }
        catch
        {
            await zip.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Opens a file below <c>uploads/</c> into memory, within the size limits.</summary>
    /// <param name="relativePath">The path below <c>uploads/</c>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The content, or <see langword="null"/> when the package does not contain the file.</returns>
    /// <exception cref="InvalidDataException">The file exceeds a size limit.</exception>
    public async ValueTask<MemoryStream?> OpenUploadAsync(string relativePath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!_uploads.TryGetValue(relativePath, out var entry))
        {
            return null;
        }

        MemoryStream content;
        var stream = await entry.OpenAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            content = await CopyAsync(stream, MaxAssetBytes, ct).ConfigureAwait(false);
        }

        _total += content.Length;
        if (_total > MaxTotalBytes)
        {
            await content.DisposeAsync().ConfigureAwait(false);
            throw new InvalidDataException("The package is too large.");
        }

        content.Position = 0;
        return content;
    }

    public async ValueTask DisposeAsync()
    {
        if (_zip is not null)
        {
            await _zip.DisposeAsync().ConfigureAwait(false);
        }

        await Xml.DisposeAsync().ConfigureAwait(false);
    }

    private static bool IsSafeName(string name) =>
        name.Length is > 0 and <= 400
        && name[0] != '/'
        && !name.Contains('\\', StringComparison.Ordinal)
        && !name.Contains(':', StringComparison.Ordinal)
        && !name.Any(char.IsControl)
        && !name.Split('/').Any(s => s is ".." or "." or "");

    private static async ValueTask<MemoryStream> CopyAsync(Stream source, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            if (result.Length + read > limit)
            {
                await result.DisposeAsync().ConfigureAwait(false);
                throw new InvalidDataException("A file is too large.");
            }

            await result.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);
        }

        return result;
    }
}
