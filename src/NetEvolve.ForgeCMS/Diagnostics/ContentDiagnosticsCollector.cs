namespace NetEvolve.ForgeCMS.Diagnostics;

using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// Collects the content diagnostics. Readers see an immutable snapshot that is swapped as a whole, so a replacement is
/// atomic for them. At most <see cref="MaxPerSource"/> entries per source path and <see cref="MaxTotal"/> in total are
/// kept; the rest is counted. Text is cleaned and limited on the way in. A failure inside is logged and swallowed.
/// </summary>
internal sealed partial class ContentDiagnosticsCollector(
    ILogger<ContentDiagnosticsCollector> logger,
    IServiceProvider? services = null
) : IContentDiagnostics, IContentDiagnosticsSink
{
    internal const int MaxPerSource = 200;
    internal const int MaxTotal = 5000;

    private readonly object _gate = new();
    private volatile State _state = State.Empty;

    public int DroppedCount => _state.Dropped;

    public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null)
    {
        var all = _state.All;
        if (sourcePath is null)
        {
            return all;
        }

        var path = ContentDiagnosticText.Clean(sourcePath);
        return all.Where(e => string.Equals(e.SourcePath, path, StringComparison.Ordinal)).ToList().AsReadOnly();
    }

    public void ReplaceForSource(
        string owner,
        string sourcePath,
        IReadOnlyCollection<ContentDiagnosticEntry> entries
    ) => Replace(owner, sourcePath, entries, 0);

    public void ReplaceAll(
        string owner,
        IReadOnlyCollection<ContentDiagnosticEntry> entries,
        int droppedByReporter = 0
    ) => Replace(owner, null, entries, droppedByReporter);

    // The link checker is resolved when the first rebuild is reported, so it only exists in an application with stores that report.
    public void NotifyIndexRebuilt()
    {
        try
        {
            services?.GetService<ContentLinkChecker>()?.Request();
        }
        catch (Exception ex)
        {
            LogReportFailed(logger, ex);
        }
    }

    // path == null: the whole owner is replaced.
    private void Replace(string? owner, string? path, IReadOnlyCollection<ContentDiagnosticEntry>? entries, int dropped)
    {
        try
        {
            var name = ContentDiagnosticText.Clean(owner);
            var scope = path is null ? null : ContentDiagnosticText.Clean(path);
            var groups = Group(entries, scope, ref dropped);
            lock (_gate)
            {
                var slots = new Dictionary<(string, string), Slot>(_state.Slots);
                foreach (
                    var key in slots.Keys.Where(k => k.Item1 == name && (scope is null || k.Item2 == scope)).ToList()
                )
                {
                    _ = slots.Remove(key);
                }

                var perPath = new Dictionary<string, int>(StringComparer.Ordinal);
                var total = 0;
                foreach (var (key, slot) in slots)
                {
                    perPath[key.Item2] = perPath.GetValueOrDefault(key.Item2) + slot.Entries.Length;
                    total += slot.Entries.Length;
                }

                var droppedHere = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [scope ?? string.Empty] = dropped,
                };
                foreach (var (groupPath, list) in groups.OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var room = Math.Min(MaxPerSource - perPath.GetValueOrDefault(groupPath), MaxTotal - total);
                    var take = Math.Max(0, Math.Min(room, list.Count));
                    if (take < list.Count)
                    {
                        droppedHere[groupPath] = droppedHere.GetValueOrDefault(groupPath) + list.Count - take;
                    }

                    total += take;
                    slots[(name, groupPath)] = new([.. list.Take(take)], 0);
                }

                foreach (var (droppedPath, count) in droppedHere.Where(d => d.Value > 0))
                {
                    var key = (name, droppedPath);
                    slots[key] = new(slots.TryGetValue(key, out var kept) ? kept.Entries : [], count);
                }

                if (!SameAs(_state.Slots, slots))
                {
                    _state = State.From(slots);
                }
            }
        }
        catch (Exception ex)
        {
            LogReportFailed(logger, ex);
        }
    }

    // Cleans the entries and keeps at most MaxPerSource per path and MaxTotal overall; the rest only counts.
    private static Dictionary<string, List<ContentDiagnosticEntry>> Group(
        IReadOnlyCollection<ContentDiagnosticEntry>? entries,
        string? scope,
        ref int dropped
    )
    {
        dropped = Math.Max(0, dropped);
        var groups = new Dictionary<string, List<ContentDiagnosticEntry>>(StringComparer.Ordinal);
        var kept = 0;
        foreach (var entry in entries ?? [])
        {
            if (entry is null)
            {
                continue;
            }

            var path = scope ?? ContentDiagnosticText.Clean(entry.SourcePath);
            if (kept >= MaxTotal || (groups.TryGetValue(path, out var existing) && existing.Count >= MaxPerSource))
            {
                dropped = dropped == int.MaxValue ? dropped : dropped + 1;
                continue;
            }

            if (existing is null)
            {
                groups[path] = existing = [];
            }

            existing.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticText.Clean(entry.Code),
                    path,
                    entry.Line is > 0 ? entry.Line : null,
                    entry.Column is > 0 ? entry.Column : null,
                    ContentDiagnosticText.Clean(entry.Message)
                )
                {
                    Arguments = ContentDiagnosticArguments.Create(entry.Arguments.Values),
                }
            );
            kept++;
        }

        return groups;
    }

    private static bool SameAs(Dictionary<(string, string), Slot> before, Dictionary<(string, string), Slot> after)
    {
        if (before.Count != after.Count)
        {
            return false;
        }

        foreach (var (key, slot) in after)
        {
            if (
                !before.TryGetValue(key, out var old)
                || old.Dropped != slot.Dropped
                || !old.Entries.AsSpan().SequenceEqual(slot.Entries)
            )
            {
                return false;
            }
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A content diagnostic could not be recorded; it is skipped.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);

    private sealed record Slot(ContentDiagnosticEntry[] Entries, int Dropped);

    private sealed record State(
        Dictionary<(string, string), Slot> Slots,
        ImmutableArray<ContentDiagnosticEntry> All,
        int Dropped
    )
    {
        public static State Empty { get; } = new([], [], 0);

        public static State From(Dictionary<(string, string), Slot> slots) =>
            new(
                slots,
                [
                    .. slots
                        .Values.SelectMany(s => s.Entries)
                        .Distinct()
                        .OrderBy(e => e.SourcePath, StringComparer.Ordinal)
                        .ThenBy(e => e.Code, StringComparer.Ordinal)
                        .ThenBy(e => e.Line)
                        .ThenBy(e => e.Message, StringComparer.Ordinal),
                ],
                (int)Math.Min(int.MaxValue, slots.Values.Sum(s => (long)s.Dropped))
            );
    }
}
