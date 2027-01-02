namespace NetEvolve.ForgeCMS.Export;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Writes the published site as static files.</summary>
public static class ForgeCmsExportExtensions
{
    /// <summary>
    /// Renders every published page and every overview (with its follow-up pages in path style) and writes each as
    /// <c>&lt;address&gt;/index.html</c> below <paramref name="outputDirectory"/>. Media below <c>/media</c> and the page-local files of
    /// published pages are copied to the addresses the site serves them at, read only through the asset store; a file the site
    /// would not show inline, or that a static host would run, is skipped with a warning. Theme assets below <c>/_content</c> are
    /// written at their plain and fingerprinted addresses from the endpoints of <c>MapStaticAssets()</c>; a host without them gets one warning. Drafts, redirects and error pages are
    /// never written. A broken page is reported as failed and does not stop the export.
    /// Nothing is ever deleted. The application need not be started: the route index is refreshed first and no hosted
    /// service runs.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <param name="outputDirectory">
    /// The target directory, chosen by the operator. It is created when missing. It must not be, contain or lie inside the
    /// content root, the application directory or a directory announced through
    /// <see cref="NetEvolve.ForgeCMS.Abstractions.Storage.IProtectedDirectoryProvider"/>, must not directly contain a
    /// <c>forgecms.yaml</c>, and neither it nor anything written below it may be a symbolic link.
    /// </param>
    /// <param name="overwrite">When <see langword="false"/>, a directory that already has entries is refused.</param>
    /// <param name="cancellationToken">A token that cancels the export.</param>
    /// <returns>The exported, skipped and failed items.</returns>
    /// <exception cref="ArgumentException">The directory is not allowed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The directory is not empty and <paramref name="overwrite"/> is <see langword="false"/>, or no protected directory
    /// provider is registered or one of them fails or returns an invalid entry (the export fails closed).
    /// </exception>
    public static async Task<ExportResult> ExportForgeCmsAsync(
        this WebApplication app,
        string outputDirectory,
        bool overwrite = false,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(app);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var scope = app.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            // A host that never started has loaded nothing yet. No hosted service is started for it.
            await scope
                .ServiceProvider.GetRequiredService<IContentRouteIndex>()
                .RefreshAsync(cancellationToken)
                .ConfigureAwait(false);
            return await scope
                .ServiceProvider.GetRequiredService<StaticExporter>()
                .ExportAsync(outputDirectory, overwrite, ((IEndpointRouteBuilder)app).DataSources, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
