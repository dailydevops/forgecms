namespace NetEvolve.ForgeCMS.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// The warnings one render of one page produced (unknown slot, directive limits). Rendering is lazy, so the list is
/// complete only after the page was rendered; it is then reported in one piece and replaces the earlier warnings of
/// the page. Thread-safe and bounded.
/// </summary>
internal sealed class RenderWarnings(string path)
{
    private readonly object _gate = new();
    private readonly List<ContentDiagnosticEntry> _entries = [];

    internal string Path { get; } = path;

    internal void Add(string code, string message, ContentDiagnosticArguments? arguments = null)
    {
        lock (_gate)
        {
            if (_entries.Count < ContentDiagnosticsCollector.MaxPerSource)
            {
                _entries.Add(
                    new(ContentDiagnosticSeverity.Warning, code, Path, null, null, message)
                    {
                        Arguments = arguments ?? ContentDiagnosticArguments.Empty,
                    }
                );
            }
        }
    }

    internal IReadOnlyCollection<ContentDiagnosticEntry> Snapshot()
    {
        lock (_gate)
        {
            return [.. _entries];
        }
    }
}
