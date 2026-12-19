namespace NetEvolve.ForgeCMS.Search;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Finds out whether published content (or a registered document) lies at the address of the search page, and reports it
/// as <see cref="ContentDiagnosticCodes.SearchShadowed"/> after every build and every item update of the search index.
/// The entries of the owner are replaced as a whole, so the entry disappears with the content.
/// </summary>
internal static class SearchShadows
{
    internal const string Owner = "core.search.shadow";

    /// <summary>Gets what holds the address instead of the search, or <see langword="null"/> when the search is free there.</summary>
    internal static async ValueTask<(string Source, string File)?> FindAsync(
        SearchSettings settings,
        DocumentRegistry? documents,
        IContentRouteIndex index,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var resolution = await index.ResolveAsync(settings.Address, ct).ConfigureAwait(false);
        if (!DocumentRegistry.IsFree(resolution))
        {
            var file = resolution switch
            {
                PageRoute page => page.Path.Value,
                PageAssetRoute asset => asset.Path.Value,
                _ => RouteResolver.Describe(resolution),
            };
            return (resolution is PageRoute or PageAssetRoute ? file : settings.Address, file);
        }

        return documents?.Find(settings.Address) is not null
            ? (settings.Address, "the document registered at this address")
            : null;
    }

    internal static async Task ReportAsync(
        SearchSettings settings,
        DocumentRegistry? documents,
        IContentRouteIndex index,
        IContentDiagnosticsSink sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var found = new List<ContentDiagnosticEntry>();
        if (
            settings.IsAvailable
            && await FindAsync(settings, documents, index, ct).ConfigureAwait(false) is var (source, file)
        )
        {
            found.Add(
                new(
                    ContentDiagnosticSeverity.Warning,
                    ContentDiagnosticCodes.SearchShadowed,
                    source,
                    null,
                    null,
                    $"The search page at '{settings.Address}' is hidden by {file}, which is served there; the search is off at that address."
                )
                {
                    Arguments = ContentDiagnosticArguments.Of(("address", settings.Address), ("file", file)),
                }
            );
        }

        sink.ReplaceAll(Owner, found);
    }
}
