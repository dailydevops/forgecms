namespace NetEvolve.ForgeCMS.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Reports every registered document that published content hides, after each index rebuild. The entries of the owner are
/// replaced as a whole, so an entry disappears when the content does. At most one entry per registered document.
/// </summary>
internal static class DocumentShadows
{
    internal const string Owner = "core.documents";

    internal static async Task ReportAsync(
        DocumentRegistry? documents,
        IContentRouteIndex index,
        IContentDiagnosticsSink sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (documents is null)
        {
            return;
        }

        var found = new List<ContentDiagnosticEntry>();
        var dropped = 0;
        foreach (var document in documents.All.OrderBy(d => d.Address, StringComparer.Ordinal))
        {
            var resolution = await index.ResolveAsync(document.Address, ct).ConfigureAwait(false);
            if (DocumentRegistry.IsFree(resolution))
            {
                continue;
            }

            if (found.Count >= ContentDiagnosticsCollector.MaxTotal)
            {
                dropped++;
                continue;
            }

            var (source, kind, name, value) = resolution switch
            {
                PageRoute page => (page.Path.Value, "file", "file", page.Path.Value),
                PageAssetRoute file => (file.Path.Value, "file", "file", file.Path.Value),
                RouteRedirect redirect => (document.Address, "alias", "target", redirect.Target),
                SectionOverviewRoute overview => (document.Address, "overview", "name", overview.Collection),
                // The set of resolutions is closed: what remains here is a tag or category page or overview.
                _ => (document.Address, "term", null, null),
            };
            var pairs = new List<(string, string)> { ("kind", kind), ("address", document.Address) };
            if (document.Plugin is not null)
            {
                pairs.Add(("plugin", document.Plugin));
            }

            if (name is not null && value is not null)
            {
                pairs.Add((name, value));
            }

            found.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.DocumentShadowed,
                    source,
                    null,
                    null,
                    $"The document at '{document.Address}'{(document.Plugin is null ? string.Empty : $" (plugin '{document.Plugin}')")} is hidden by {RouteResolver.Describe(resolution)}, which is served there instead."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of([.. pairs]),
                }
            );
        }

        sink.ReplaceAll(Owner, found, dropped);
    }
}
