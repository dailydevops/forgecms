namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>An <see cref="IContentDiagnosticsSink"/> that remembers what the last <c>ReplaceAll</c> carried.</summary>
internal sealed class RecordingSink : IContentDiagnosticsSink
{
    private int _calls;
    private volatile IReadOnlyCollection<ContentDiagnosticEntry> _entries = [];
    private int _dropped;

    internal int Calls => Volatile.Read(ref _calls);

    internal IReadOnlyCollection<ContentDiagnosticEntry> Entries => _entries;

    internal int Dropped => Volatile.Read(ref _dropped);

    public void ReplaceForSource(
        string owner,
        string sourcePath,
        IReadOnlyCollection<ContentDiagnosticEntry> entries
    ) => _ = Interlocked.Increment(ref _calls);

    public void ReplaceAll(string owner, IReadOnlyCollection<ContentDiagnosticEntry> entries, int droppedByReporter = 0)
    {
        _ = Interlocked.Increment(ref _calls);
        _entries = entries;
        Volatile.Write(ref _dropped, droppedByReporter);
    }

    public void NotifyIndexRebuilt() { }
}
