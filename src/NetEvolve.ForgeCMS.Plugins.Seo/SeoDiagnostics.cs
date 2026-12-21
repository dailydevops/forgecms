namespace NetEvolve.ForgeCMS.Plugins.Seo;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>Reports <c>SeoImageInvalid</c> through the diagnostics sink: no file, no line, one entry per value or page.</summary>
internal sealed class SeoDiagnostics(IContentDiagnosticsSink? sink = null)
{
    internal const string Owner = "plugin.seo";
    internal const int MaxEntries = 100;

    private readonly Lock _gate = new();
    private readonly HashSet<string> _defaults = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pages = new(StringComparer.Ordinal);

    internal void DefaultImageInvalid(string value) => Add(_defaults, value);

    internal void PageImageInvalid(string title) => Add(_pages, title);

    private void Add(HashSet<string> set, string name)
    {
        if (sink is null)
        {
            return;
        }

        lock (_gate)
        {
            if (_defaults.Count + _pages.Count >= MaxEntries || !set.Add(name))
            {
                return;
            }

            sink.ReplaceAll(
                Owner,
                [
                    .. Entries(_defaults, "default", "value", v =>
                        $"The DefaultImage option '{v}' is not a usable address; it is left out."
                    ),
                    .. Entries(_pages, "page", "page", p =>
                        $"The image of the page '{p}' is not a usable address; it is left out."
                    ),
                ]
            );
        }
    }

    private static IEnumerable<ContentDiagnosticEntry> Entries(
        HashSet<string> values,
        string kind,
        string argument,
        Func<string, string> message
    ) =>
        values
            .Order(StringComparer.Ordinal)
            .Select(v => new ContentDiagnosticEntry(
                ContentDiagnosticSeverity.Warning,
                ContentDiagnosticCodes.SeoImageInvalid,
                string.Empty,
                null,
                null,
                message(v)
            )
            {
                Arguments = ContentDiagnosticArguments.Of(("kind", kind), (argument, v)),
            });
}
