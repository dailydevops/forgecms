namespace NetEvolve.ForgeCMS.Audit;

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Keeps the audit log as JSON Lines: one record per line, one file per month (<c>audit-2031-05.jsonl</c>), a continuation
/// file (<c>audit-2031-05.1.jsonl</c>) once a file would exceed the size limit. Files are only appended to. The month is
/// the one of the clock at append time, so reading the files backwards is the reverse of the append order. One host
/// process writes a directory; the lock below serializes the writers of that process.
/// </summary>
internal sealed partial class FileAuditStore(
    IOptions<ForgeCmsOptions> options,
    TimeProvider time,
    ILogger<FileAuditStore> logger,
    IContentDiagnosticsSink? sink = null,
    long maxFileBytes = FileAuditStore.DefaultMaxFileBytes
) : IAuditStore
{
    internal const long DefaultMaxFileBytes = 64L * 1024 * 1024;
    internal const string DiagnosticOwner = "audit.store";

    // One entry is far below this (bounded fields, escaped); a longer line is not ours.
    private const int MaxLineBytes = 64 * 1024;

    // Bounds the work of one read when a filter matches little: about 256 MiB of log.
    private const long MaxScanBytes = 4 * DefaultMaxFileBytes;

    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;
    private static readonly JsonWriterOptions Writer = new() { Indented = false };

    [GeneratedRegex(@"^audit-(?<y>\d{4})-(?<m>0[1-9]|1[0-2])(\.(?<i>\d{1,6}))?\.jsonl$", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    private readonly Lock _gate = new();
    private readonly long _maxFileBytes =
        maxFileBytes > 0 ? maxFileBytes : throw new ArgumentOutOfRangeException(nameof(maxFileBytes));
    private string? _directory;
    private string? _month;
    private int _index;
    private bool _failing;
    private long _skipped;

    /// <summary>Gets how many lines reads have skipped because they were malformed, too long or not a valid entry.</summary>
    internal long SkippedLines => Interlocked.Read(ref _skipped);

    /// <summary>Sets the validated directory and applies the retention. Called once at start.</summary>
    internal void Initialize(string directory)
    {
        _directory = directory;
        try
        {
            CreateDirectory(directory);
            ApplyRetention(directory, Month(time.GetUtcNow()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The first append reports it as a failed write; the start must not fail for an unwritable file system.
            LogInitializeFailed(logger, ex.GetType().Name);
        }
    }

    public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Directory();
        var line = Serialize(entry);
        // ponytail: small synchronous writes under one lock; a high-volume log would need a queue and a writer task.
        lock (_gate)
        {
            try
            {
                var month = Month(time.GetUtcNow());
                CreateDirectory(directory);
                if (_month != month)
                {
                    ApplyRetention(directory, month);
                    _month = month;
                    _index = LastIndex(directory, month);
                }

                Write(directory, month, line);
                if (_failing)
                {
                    _failing = false;
                    Report([]);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _failing = true;
                ReportFailure(entry, ex, _month is null ? "audit" : FileFor(_month, _index));
            }
        }

        return ValueTask.CompletedTask;
    }

    private void ReportFailure(AuditEntry entry, Exception ex, string file)
    {
        // Never the subject id: it is personal data. The path is content structure, cleaned for the log.
        LogWriteFailed(
            logger,
            ex.GetType().Name,
            ContentDiagnosticText.Clean(entry.Id),
            entry.Timestamp.ToString("O", CultureInfo.InvariantCulture),
            entry.Source,
            entry.Action,
            entry.TargetType,
            ContentDiagnosticText.Clean(entry.Target),
            ContentDiagnosticText.Clean(entry.TargetId),
            ContentDiagnosticText.Clean(entry.Version)
        );
        Report([
            new ContentDiagnosticEntry(
                ContentDiagnosticSeverity.Warning,
                ContentDiagnosticCodes.AuditWriteFailed,
                file,
                null,
                null,
                $"An audit entry could not be written to '{file}' ({ex.GetType().Name}); it is in the application log."
            )
            {
                Arguments = ContentDiagnosticArguments.Of(("file", file)),
            },
        ]);
    }

    public async ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        var directory = _directory ?? Configured();
        if (directory is null || !System.IO.Directory.Exists(directory))
        {
            return new AuditPage([], false);
        }

        var wanted = query.Skip + query.PageSize + 1;
        var matches = new List<AuditEntry>();
        long scanned = 0;
        var skipped = 0;
        var capped = false;
        foreach (var path in FilesNewestFirst(directory))
        {
            using var stream = new FileStream(
                path,
                new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                }
            );
            await foreach (var raw in ReverseLinesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                scanned += (raw?.Length ?? MaxLineBytes) + 1;
                if (scanned > MaxScanBytes)
                {
                    capped = true;
                    break;
                }

                // An overlong line is not ours and counts; a blank line is no record and is ignored.
                if (raw is null)
                {
                    skipped++;
                    continue;
                }

                if (raw.Length == 0)
                {
                    continue;
                }

                if (!TryParse(raw, out var entry))
                {
                    skipped++;
                    continue;
                }

                if (Matches(entry, query))
                {
                    matches.Add(entry);
                }

                if (matches.Count >= wanted)
                {
                    break;
                }
            }

            if (capped || matches.Count >= wanted)
            {
                break;
            }
        }

        if (skipped > 0)
        {
            _ = Interlocked.Add(ref _skipped, skipped);
            LogSkipped(logger, skipped);
        }

        var window = matches.Skip(query.Skip).Take(query.PageSize + 1).ToList();
        var hasMore = window.Count > query.PageSize || capped;
        return new AuditPage(window.Count > query.PageSize ? window[..query.PageSize] : window, hasMore);
    }

    private static bool Matches(AuditEntry e, AuditQuery q) =>
        (q.From is null || e.Timestamp >= q.From)
        && (q.To is null || e.Timestamp < q.To)
        && (q.SubjectId is null || string.Equals(e.SubjectId, q.SubjectId, StringComparison.Ordinal))
        && (q.TargetType is null || e.TargetType == q.TargetType);

    private string Directory() =>
        _directory
        ?? Configured()
        ?? throw new InvalidOperationException("The audit log has no data directory configured.");

    // Only when the host did not run the start check (no host): the configured path, unchecked.
    private string? Configured() =>
        options.Value.Audit.DataDirectory is { } d && !string.IsNullOrWhiteSpace(d)
            ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(d))
            : null;

    private void Report(IReadOnlyCollection<ContentDiagnosticEntry> entries)
    {
        try
        {
            sink?.ReplaceAll(DiagnosticOwner, entries);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReportFailed(logger, ex);
        }
    }

    private static string Month(DateTimeOffset now) =>
        now.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static string FileFor(string month, int index) =>
        index == 0 ? $"audit-{month}.jsonl" : $"audit-{month}.{index.ToString(CultureInfo.InvariantCulture)}.jsonl";

    private static void CreateDirectory(string directory)
    {
        if (System.IO.Directory.Exists(directory))
        {
            return;
        }

        _ = OperatingSystem.IsWindows()
            ? System.IO.Directory.CreateDirectory(directory)
            : System.IO.Directory.CreateDirectory(directory, OwnerDirectory);
    }

    private static int LastIndex(string directory, string month) =>
        System
            .IO.Directory.EnumerateFiles(directory, $"audit-{month}*.jsonl")
            .Select(f => FileName().Match(Path.GetFileName(f)))
            .Where(m => m.Success && $"{m.Groups["y"].Value}-{m.Groups["m"].Value}" == month)
            .Select(m => m.Groups["i"].Success ? int.Parse(m.Groups["i"].Value, CultureInfo.InvariantCulture) : 0)
            .DefaultIfEmpty(0)
            .Max();

    // Newest first: later month, then higher continuation index.
    private static IEnumerable<string> FilesNewestFirst(string directory) =>
        System
            .IO.Directory.EnumerateFiles(directory, "audit-*.jsonl")
            .Select(f => (Path: f, Match: FileName().Match(Path.GetFileName(f))))
            .Where(f => f.Match.Success)
            .OrderByDescending(f => f.Match.Groups["y"].Value + f.Match.Groups["m"].Value, StringComparer.Ordinal)
            .ThenByDescending(f =>
                f.Match.Groups["i"].Success ? int.Parse(f.Match.Groups["i"].Value, CultureInfo.InvariantCulture) : 0
            )
            .Select(f => f.Path);

    // Deletes whole month files that lie more than the configured months before the current month; nothing else.
    private void ApplyRetention(string directory, string currentMonth)
    {
        if (options.Value.Audit.RetentionMonths is not { } months)
        {
            return;
        }

        var current =
            int.Parse(currentMonth[..4], CultureInfo.InvariantCulture) * 12
            + int.Parse(currentMonth[5..], CultureInfo.InvariantCulture);
        foreach (var path in System.IO.Directory.EnumerateFiles(directory, "audit-*.jsonl"))
        {
            var match = FileName().Match(Path.GetFileName(path));
            if (!match.Success)
            {
                continue;
            }

            var age =
                current
                - (
                    int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture) * 12
                    + int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture)
                );
            if (age > months && new FileInfo(path).LinkTarget is null)
            {
                File.Delete(path);
            }
        }
    }

    private void Write(string directory, string month, byte[] line)
    {
        var open = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate,
            Access = FileAccess.ReadWrite,
            Share = FileShare.Read,
        };
        if (!OperatingSystem.IsWindows())
        {
            open.UnixCreateMode = OwnerFile;
        }

        while (true)
        {
            using var stream = new FileStream(Path.Combine(directory, FileFor(month, _index)), open);
            var length = stream.Length;
            if (length > 0 && length + line.Length > _maxFileBytes)
            {
                _index++;
                continue;
            }

            // A crash can leave a last line without its end; the new record starts on a line of its own.
            var broken = false;
            if (length > 0)
            {
                stream.Position = length - 1;
                broken = stream.ReadByte() != '\n';
            }

            stream.Position = length;
            if (broken)
            {
                stream.WriteByte((byte)'\n');
            }

            stream.Write(line);
            return;
        }
    }

    // The JSON writer escapes quotes, backslashes, control characters and non-ASCII, so a value never holds a raw line break.
    private static byte[] Serialize(AuditEntry entry)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, Writer))
        {
            json.WriteStartObject();
            json.WriteString("id", entry.Id);
            json.WriteString("ts", entry.Timestamp.ToString("O", CultureInfo.InvariantCulture));
            WriteOptional(json, "sub", entry.SubjectId);
            json.WriteString("src", entry.Source.ToString());
            json.WriteString("act", entry.Action.ToString());
            json.WriteString("type", entry.TargetType.ToString());
            json.WriteString("target", entry.Target);
            WriteOptional(json, "tid", entry.TargetId);
            WriteOptional(json, "ver", entry.Version);
            json.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    private static void WriteOptional(Utf8JsonWriter json, string name, string? value)
    {
        if (value is not null)
        {
            json.WriteString(name, value);
        }
    }

    private static bool TryParse(byte[] line, out AuditEntry entry)
    {
        entry = null!;
        try
        {
            using var document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 2 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            string? Text(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;

            if (
                !DateTimeOffset.TryParse(
                    Text("ts"),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var at
                )
                || !Enum.TryParse<AuditSource>(Text("src"), out var source)
                || !Enum.TryParse<AuditAction>(Text("act"), out var action)
                || !Enum.TryParse<AuditTargetType>(Text("type"), out var type)
            )
            {
                return false;
            }

            entry = new AuditEntry(
                Text("id")!,
                at,
                Text("sub"),
                source,
                action,
                type,
                Text("target")!,
                Text("tid"),
                Text("ver")
            );
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Yields the lines of a stream from the end to the start. A line longer than the limit and a blank line come
    /// back as <see langword="null"/> or empty, never as data.
    /// </summary>
    private static async IAsyncEnumerable<byte[]?> ReverseLinesAsync(
        Stream stream,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int block = 16 * 1024;
        var buffer = new byte[block];
        var position = stream.Length;
        var carry = new List<byte>();
        var overlong = false;
        while (position > 0)
        {
            var size = (int)Math.Min(block, position);
            position -= size;
            stream.Position = position;
            await stream.ReadExactlyAsync(buffer.AsMemory(0, size), cancellationToken).ConfigureAwait(false);
            for (var i = size - 1; i >= 0; i--)
            {
                if (buffer[i] == '\n')
                {
                    // The carry holds the bytes after this line break, in reverse.
                    if (carry.Count > 0 || overlong)
                    {
                        yield return Take(carry, ref overlong);
                    }
                    else
                    {
                        yield return [];
                    }
                }
                else if (carry.Count < MaxLineBytes)
                {
                    carry.Add(buffer[i]);
                }
                else
                {
                    overlong = true;
                }
            }
        }

        if (carry.Count > 0 || overlong)
        {
            yield return Take(carry, ref overlong);
        }
    }

    private static byte[]? Take(List<byte> carry, ref bool overlong)
    {
        var result = overlong ? null : Enumerable.Reverse(carry).ToArray();
        carry.Clear();
        overlong = false;
        return result;
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "An audit entry could not be written ({Reason}). Entry {EntryId} at {Timestamp}: source {Source}, action {Action}, target type {TargetType}, target '{Target}', target id '{TargetId}', version '{Version}'."
    )]
    private static partial void LogWriteFailed(
        ILogger logger,
        string reason,
        string entryId,
        string timestamp,
        AuditSource source,
        AuditAction action,
        AuditTargetType targetType,
        string target,
        string targetId,
        string version
    );

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The audit log skipped {Count} line(s) that were malformed, too long or not a valid entry."
    )]
    private static partial void LogSkipped(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit directory could not be prepared ({Reason}).")]
    private static partial void LogInitializeFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit diagnostic could not be reported.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
