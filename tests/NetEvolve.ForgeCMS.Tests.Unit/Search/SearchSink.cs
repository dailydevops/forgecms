namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Keeps the entries per owner and source like the collector does.</summary>
internal sealed class SearchSink : IContentDiagnosticsSink
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Owner, string Source), IReadOnlyCollection<ContentDiagnosticEntry>> _bySource =
    [];

    internal int DroppedByReporter { get; private set; }

    /// <summary>When set, <see cref="ReplaceAll"/> throws it.</summary>
    internal Exception? Failure { get; set; }

    internal IReadOnlyList<ContentDiagnosticEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _bySource.Values.SelectMany(v => v)];
            }
        }
    }

    public void ReplaceForSource(string owner, string sourcePath, IReadOnlyCollection<ContentDiagnosticEntry> entries)
    {
        lock (_gate)
        {
            _bySource[(owner, sourcePath)] = entries;
        }
    }

    public void ReplaceAll(string owner, IReadOnlyCollection<ContentDiagnosticEntry> entries, int droppedByReporter = 0)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        lock (_gate)
        {
            foreach (var key in _bySource.Keys.Where(k => k.Owner == owner).ToList())
            {
                _ = _bySource.Remove(key);
            }

            foreach (var group in entries.GroupBy(e => e.SourcePath))
            {
                _bySource[(owner, group.Key)] = [.. group];
            }

            DroppedByReporter = droppedByReporter;
        }
    }

    public void NotifyIndexRebuilt() { }
}
