namespace NetEvolve.ForgeCMS.Metrics;

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Keeps the counters in one JSON file per month (<c>metrics-2031-05.json</c>, version 1). Every write rewrites the whole
/// month through a temporary file and an atomic rename, so a crash leaves the old file or the new one. The file holds
/// counters per day and nothing else. One host process writes a directory; the lock below serializes the writers of that
/// process, and no lock file protects against a second process.
/// </summary>
internal sealed partial class FileMetricsStore(
    IOptions<ForgeCmsOptions> options,
    TimeProvider time,
    ILogger<FileMetricsStore> logger,
    IContentDiagnosticsSink? sink = null
) : IMetricsStore, IMetricsCollectiveStore
{
    internal const string DiagnosticOwner = "metrics.store";
    internal const int Version = 1;
    internal const int MaxDamagedFilesPerMonth = 3;

    // 31 days of 5,000 addresses of 256 characters are about 42 MiB; a larger file is not ours.
    private const long MaxFileBytes = 64L * 1024 * 1024;
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    [GeneratedRegex(
        @"^metrics-(?<y>\d{4})-(?<m>0[1-9]|1[0-2])\.json(?<damaged>\.damaged-[0-9TZ]+)?$",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex FileName();

    private readonly Lock _gate = new();
    private readonly HashSet<string> _warned = [];
    private string? _directory;
    private string? _cachedMonth;
    private SortedDictionary<DateOnly, DayCounters> _cached = [];
    private int _retentionMonth;

    // The reason word of a month damaged in this run; a file sidelined earlier has none ("unknown").
    private readonly Dictionary<string, string> _reasons = [];

    /// <summary>Sets the validated directory, applies the retention and reports a damaged file of the current month.</summary>
    internal void Initialize(string directory)
    {
        _directory = directory;
        try
        {
            CreateDirectory(directory);
            lock (_gate)
            {
                ApplyRetention(directory);
                RemoveStaleTemporaryFiles(directory);
                ReportSidelined(directory);
                // Only to warn early; the file is sidelined by the first write.
                _ = Load(directory, MonthOf(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The first write reports it; the start must not fail for an unwritable file system.
            LogInitializeFailed(logger, ex.GetType().Name);
        }
    }

    public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) =>
        AddAsync(batch, 0, cancellationToken);

    public ValueTask AddAsync(MetricsBatch batch, long collectiveViews, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        cancellationToken.ThrowIfCancellationRequested();
        batch.Validate();
        var directory = Directory();
        var month = MonthOf(batch.Day);
        // ponytail: synchronous, whole-month rewrite under one lock, once per flush; shard or append if a month ever grows too large.
        lock (_gate)
        {
            if (_retentionMonth != CurrentMonthNumber())
            {
                ApplyRetention(directory);
                ReportSidelined(directory);
            }

            CreateDirectory(directory);
            if (_cachedMonth != month)
            {
                var loaded = Load(directory, month);
                if (loaded.Damaged is not null)
                {
                    _reasons[month] = loaded.Damaged;
                    Sideline(directory, month);
                    ReportSidelined(directory);
                }

                _cached = loaded.Days ?? [];
                _cachedMonth = month;
            }

            // The new state is built next to the old one and replaces it only when the file is written.
            var day = _cached.TryGetValue(batch.Day, out var current) ? current.Clone() : new DayCounters();
            day.Apply(batch, collectiveViews);
            var next = new SortedDictionary<DateOnly, DayCounters>(_cached) { [batch.Day] = day };
            Write(directory, month, next);
            _cached = next;
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        query.Validate();
        var directory = _directory;
        var days = new List<MetricsDay>();
        if (directory is null || !System.IO.Directory.Exists(directory))
        {
            return ValueTask.FromResult(new MetricsReport(days, false));
        }

        lock (_gate)
        {
            for (
                var first = new DateOnly(query.From.Year, query.From.Month, 1);
                first <= query.To;
                first = first.AddMonths(1)
            )
            {
                var month = MonthOf(first);
                var source = _cachedMonth == month ? _cached : Load(directory, month).Days;
                foreach (var (date, counters) in source ?? [])
                {
                    if (date >= query.From && date <= query.To)
                    {
                        days.Add(counters.ToDay(date));
                    }
                }
            }
        }

        return ValueTask.FromResult(new MetricsReport(days, false));
    }

    private string Directory() =>
        _directory ?? throw new InvalidOperationException("The metrics store has no data directory.");

    private static string MonthOf(DateOnly day) => day.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static string FileFor(string month) => $"metrics-{month}.json";

    private int CurrentMonthNumber()
    {
        var now = time.GetUtcNow().UtcDateTime;
        return (now.Year * 12) + now.Month;
    }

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

    private readonly record struct Loaded(SortedDictionary<DateOnly, DayCounters>? Days, string? Damaged);

    // A missing file is an empty month. A damaged file is reported once and counts as empty; it is never repaired.
    private Loaded Load(string directory, string month)
    {
        var path = Path.Combine(directory, FileFor(month));
        if (!File.Exists(path))
        {
            return new Loaded(null, null);
        }

        // A file that cannot be read throws (not damaged: it stays as it is).
        var reason = TryParse(path, month, out var days);
        if (reason is null)
        {
            return new Loaded(days, null);
        }

        if (_warned.Add(month))
        {
            LogDamaged(logger, FileFor(month), reason);
        }

        return new Loaded(null, reason);
    }

    // Returns the reason the file is damaged, or null. Never a content of the file.
    private static string? TryParse(string path, string month, out SortedDictionary<DateOnly, DayCounters>? days)
    {
        days = null;
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (stream.Length > MaxFileBytes)
            {
                return "tooLarge";
            }

            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }

        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "invalidJson";
            }

            var version = false;
            JsonElement daysElement = default;
            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "version":
                        if (
                            property.Value.ValueKind != JsonValueKind.Number
                            || !property.Value.TryGetInt32(out var v)
                            || v != Version
                        )
                        {
                            return "wrongVersion";
                        }

                        version = true;
                        break;
                    case "days" when property.Value.ValueKind == JsonValueKind.Object:
                        daysElement = property.Value;
                        break;
                    default:
                        return "invalidJson";
                }
            }

            if (!version || daysElement.ValueKind != JsonValueKind.Object)
            {
                return "invalidJson";
            }

            var result = new SortedDictionary<DateOnly, DayCounters>();
            foreach (var entry in daysElement.EnumerateObject())
            {
                if (
                    !DateOnly.TryParseExact(
                        entry.Name,
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var date
                    )
                    || MonthOf(date) != month
                    || result.ContainsKey(date)
                )
                {
                    return "invalidJson";
                }

                if (TryParseDay(entry.Value, out var counters) is { } problem)
                {
                    return problem;
                }

                result[date] = counters!;
            }

            days = result;
            return null;
        }
        catch (JsonException)
        {
            return "invalidJson";
        }
    }

    private static string? TryParseDay(JsonElement element, out DayCounters? counters)
    {
        counters = null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            return "invalidJson";
        }

        Dictionary<string, long>? views = null;
        long? searches = null;
        long? without = null;
        foreach (var property in element.EnumerateObject())
        {
            switch (property.Name)
            {
                case "pageViews" when views is null && property.Value.ValueKind == JsonValueKind.Object:
                    views = new Dictionary<string, long>(StringComparer.Ordinal);
                    foreach (var view in property.Value.EnumerateObject())
                    {
                        if (view.Name != MetricsLimits.CollectiveKey && !MetricsLimits.IsValidKey(view.Name))
                        {
                            return "invalidKey";
                        }

                        if (
                            view.Value.ValueKind != JsonValueKind.Number
                            || !view.Value.TryGetInt64(out var count)
                            || count < 1
                        )
                        {
                            return "negativeCount";
                        }

                        if (!views.TryAdd(view.Name, count))
                        {
                            return "invalidKey";
                        }
                    }

                    break;
                case "searches" when searches is null:
                    searches = Count(property.Value);
                    break;
                case "searchesWithoutResults" when without is null:
                    without = Count(property.Value);
                    break;
                default:
                    return "invalidJson";
            }
        }

        if (views is null || searches is null || without is null)
        {
            return "invalidJson";
        }

        if (searches < 0 || without < 0 || without > searches)
        {
            return "negativeCount";
        }

        if (views.Keys.Count(k => k != MetricsLimits.CollectiveKey) > MetricsLimits.MaxKeysPerDay)
        {
            return "tooManyAddresses";
        }

        counters = DayCounters.From(views, searches.Value, without.Value);
        return null;

        static long Count(JsonElement value) =>
            value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : -1;
    }

    // Moves the damaged file of a month aside, and keeps only the newest MaxDamagedFilesPerMonth of them.
    private void Sideline(string directory, string month)
    {
        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture);
        var target = $"{FileFor(month)}.damaged-{stamp}";
        File.Move(Path.Combine(directory, FileFor(month)), Path.Combine(directory, target), overwrite: true);
        LogSidelined(logger, FileFor(month), target);
        var old = System
            .IO.Directory.EnumerateFiles(directory, $"{FileFor(month)}.damaged-*")
            .Where(f => FileName().IsMatch(Path.GetFileName(f)))
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .Skip(MaxDamagedFilesPerMonth);
        foreach (var file in old)
        {
            File.Delete(file);
        }
    }

    // Replaces the whole set: one entry per month that has a sidelined file. The files decide, so an entry outlives a restart.
    private void ReportSidelined(string directory)
    {
        if (sink is null)
        {
            return;
        }

        try
        {
            var months = System
                .IO.Directory.EnumerateFiles(directory, "metrics-*.json.damaged-*")
                .Select(f => FileName().Match(Path.GetFileName(f)))
                .Where(m => m.Success && m.Groups["damaged"].Success)
                .Select(m => $"{m.Groups["y"].Value}-{m.Groups["m"].Value}")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            List<ContentDiagnosticEntry> entries = [];
            foreach (var month in months)
            {
                var file = FileFor(month);
                var reason = _reasons.GetValueOrDefault(month, "unknown");
                entries.Add(
                    new ContentDiagnosticEntry(
                        ContentDiagnosticSeverity.Warning,
                        ContentDiagnosticCodes.MetricsFileDamaged,
                        file,
                        null,
                        null,
                        $"The metrics file '{file}' is damaged ({reason}) and was set aside; counting continues from empty for that month."
                    )
                    {
                        Arguments = ContentDiagnosticArguments.Of(("file", file), ("reason", reason)),
                    }
                );
            }

            sink.ReplaceAll(DiagnosticOwner, entries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogReportFailed(logger, ex.GetType().Name);
        }
    }

    private static void Write(string directory, string month, SortedDictionary<DateOnly, DayCounters> days)
    {
        var final = Path.Combine(directory, FileFor(month));
        var temporary = $"{final}.tmp-{Guid.NewGuid():N}";
        var open = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            open.UnixCreateMode = OwnerFile;
        }

        try
        {
            using (var stream = new FileStream(temporary, open))
            {
                using (var json = new Utf8JsonWriter(stream))
                {
                    json.WriteStartObject();
                    json.WriteNumber("version", Version);
                    json.WriteStartObject("days");
                    foreach (var (date, day) in days)
                    {
                        json.WriteStartObject(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                        json.WriteStartObject("pageViews");
                        foreach (var (key, count) in day.PageViews.OrderBy(p => p.Key, StringComparer.Ordinal))
                        {
                            json.WriteNumber(key, count);
                        }

                        json.WriteEndObject();
                        json.WriteNumber("searches", day.Searches);
                        json.WriteNumber("searchesWithoutResults", day.SearchesWithoutResults);
                        json.WriteEndObject();
                    }

                    json.WriteEndObject();
                    json.WriteEndObject();
                }

                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, final, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort; a stale temporary file is removed at the next start.
        }
    }

    private static void RemoveStaleTemporaryFiles(string directory)
    {
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "metrics-*.json.tmp-*"))
        {
            TryDelete(file);
        }
    }

    // Deletes whole month files, and their damaged copies, that lie more than the configured months before the current month.
    private void ApplyRetention(string directory)
    {
        _retentionMonth = CurrentMonthNumber();
        if (options.Value.Metrics.RetentionMonths is not { } months || !System.IO.Directory.Exists(directory))
        {
            return;
        }

        foreach (var path in System.IO.Directory.EnumerateFiles(directory, "metrics-*"))
        {
            var match = FileName().Match(Path.GetFileName(path));
            if (!match.Success)
            {
                continue;
            }

            var age =
                _retentionMonth
                - (
                    (int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture) * 12)
                    + int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture)
                );
            if (age > months && new FileInfo(path).LinkTarget is null)
            {
                TryDelete(path);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The metrics file '{File}' is damaged ({Reason}, see the diagnostics); counting continues from empty for that month."
    )]
    private static partial void LogDamaged(ILogger logger, string file, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The damaged metrics file '{File}' was renamed to '{Renamed}'.")]
    private static partial void LogSidelined(ILogger logger, string file, string renamed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The damaged metrics files could not be reported ({Reason}).")]
    private static partial void LogReportFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The metrics directory could not be prepared ({Reason}).")]
    private static partial void LogInitializeFailed(ILogger logger, string reason);
}
