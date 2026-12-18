namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>Records what a reporter replaced.</summary>
internal sealed class RecordingSink : IContentDiagnosticsSink
{
    private readonly Lock _gate = new();
    private readonly List<(string Owner, IReadOnlyCollection<ContentDiagnosticEntry> Entries)> _calls = [];

    internal IReadOnlyList<(string Owner, IReadOnlyCollection<ContentDiagnosticEntry> Entries)> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public void ReplaceForSource(
        string owner,
        string sourcePath,
        IReadOnlyCollection<ContentDiagnosticEntry> entries
    ) => throw new NotSupportedException();

    public void ReplaceAll(string owner, IReadOnlyCollection<ContentDiagnosticEntry> entries, int droppedByReporter = 0)
    {
        lock (_gate)
        {
            _calls.Add((owner, entries));
        }
    }

    public void NotifyIndexRebuilt() { }
}
